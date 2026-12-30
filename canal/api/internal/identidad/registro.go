package identidad

import (
	"context"
	"errors"
	"net/http"
	"strings"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgconn"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/mensajeria"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Registro gratuito (feature 039, FR-005, FR-006; research R12): una cuenta con sólo un correo confirmado, sin documento ni entidad. Pedir el
// código responde igual con un correo nuevo y con uno que ya tiene cuenta; en el segundo caso el que se entera es el dueño del correo.

var (
	ErrRegistroCerrado = sobre.Nuevo(http.StatusConflict, "Canal.Registro.Cerrado", "Por ahora no se pueden crear cuentas nuevas. Inténtalo más adelante.")
	ErrCorreoEnUso     = sobre.Nuevo(http.StatusConflict, "Canal.Correo.EnUso", "Ese correo ya es de otra cuenta de Cuenta365. Usa otro, o ingresa con él.")
	ErrNombreRequerido = sobre.Nuevo(http.StatusUnprocessableEntity, "Canal.Registro.Nombre", "Escribe tu nombre.")
)

func (s *Servicio) registroAbierto(ctx context.Context) (bool, error) {
	l, err := s.q.PlatformReadiness(ctx)
	return l.LegalReady && l.PersonalReady, err
}

// iniciarRegistro atiende POST /api/v1/register/start: envía el código de una vez.
func (s *Servicio) iniciarRegistro(w http.ResponseWriter, r *http.Request) {
	inicio := time.Now()
	ctx := r.Context()
	var cuerpo struct {
		Email string `json:"email"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	abierto, err := s.registroAbierto(ctx)
	if err != nil {
		s.fallo(w, r, "no se pudo saber si el registro está abierto", err)
		return
	}
	if !abierto {
		sobre.Escribir(w, ErrRegistroCerrado)
		return
	}
	defer s.igualar(ctx, inicio)

	quien := Identificacion{Email: cuerpo.Email}.leer()
	if quien.correo == "" {
		sobre.Escribir(w, ErrCorreoInvalido)
		return
	}
	if e := s.limitarDesafios(ctx, quien.llave); e != nil {
		sobre.Escribir(w, e)
		return
	}
	_, existe, err := s.cuentaDe(ctx, quien)
	if err != nil {
		s.fallo(w, r, "no se pudo buscar la cuenta", err)
		return
	}
	id, err := s.nuevoDesafio(ctx, s.q, gen.InsertChallengeParams{Purpose: propositoRegistro, DocumentKey: quien.llave, Decoy: existe,
		ContactField: ptr("email"), ContactValue: &quien.correo})
	if err != nil {
		s.fallo(w, r, "no se pudo crear el desafío de registro", err)
		return
	}
	enviado, e := s.despachar(ctx, id, propositoRegistro, mensajeria.Correo)
	if e != nil {
		sobre.Escribir(w, e)
		return
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"challengeId": id, "sentTo": enviado.SentTo, "expiresAt": enviado.ExpiresAt})
}

// despacharAviso atiende a quien escribió un correo que no puede recibir el código: ya tiene cuenta (al registrarse) o no la tiene (al
// recuperar). En vez del código sale un aviso a ese correo, por el mismo camino, con la misma espera y las mismas fallas que un código de
// verdad, así que desde afuera no se distingue. El desafío queda con un código que nadie puede acertar.
func (s *Servicio) despacharAviso(ctx context.Context, d gen.OtpChallenge, vence time.Time) (RespuestaDeEnvio, *sobre.Error) {
	aviso := mensajeria.AvisoDeCuentaExistente
	if d.Purpose == propositoRecuperacion {
		aviso = mensajeria.AvisoDeCorreoSinCuenta
	}
	_, hash, err := NuevoSecreto()
	if err == nil {
		err = s.q.SetChallengeCode(ctx, gen.SetChallengeCodeParams{ID: d.ID, Channel: ptr("email"), CodeHash: hash, ExpiresAt: vence})
	}
	if err != nil {
		s.o.Logger.ErrorContext(ctx, "no se pudo preparar el desafío", "error", err)
		return RespuestaDeEnvio{}, sobre.ErrInesperado
	}
	if err := s.o.Mensajero.Enviar(ctx, aviso(*d.ContactValue)); err != nil {
		if errors.Is(err, mensajeria.ErrNoDisponible) {
			return RespuestaDeEnvio{}, ErrCanalNoDisponible
		}
		s.o.Logger.ErrorContext(ctx, "no se pudo enviar el código", "canal", "email", "proposito", d.Purpose, "error", err)
		return RespuestaDeEnvio{}, ErrEnvioFallido
	}
	s.auditar(ctx, "Canal.Codigo.Enviado", d.ID.String(), map[string]any{"proposito": d.Purpose, "canal": "email"})
	return RespuestaDeEnvio{SentTo: enmascararCorreo(*d.ContactValue), ExpiresAt: vence}, nil
}

// verificarRegistro atiende POST /api/v1/register/verify: el código da el permiso para terminar y los textos que hay que aceptar.
// hasDocumentAccount avisa que ya hay una cuenta con documento que usa ese correo como contacto: quizá es la suya y no necesita otra.
func (s *Servicio) verificarRegistro(w http.ResponseWriter, r *http.Request) {
	inicio := time.Now()
	ctx := r.Context()
	var cuerpo struct {
		ChallengeID uuid.UUID `json:"challengeId"`
		Code        string    `json:"code"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	defer s.igualar(ctx, inicio)
	permiso, hash, err := NuevoSecreto()
	if err != nil {
		s.fallo(w, r, "no se pudo generar el permiso", err)
		return
	}
	var correo string
	if e := s.verificarCodigo(ctx, cuerpo.ChallengeID, strings.TrimSpace(cuerpo.Code), propositoRegistro, hash,
		func(_ *gen.Queries, _ pgx.Tx, d gen.OtpChallenge) error {
			if d.ContactValue == nil {
				return ErrDesafioVencido
			}
			correo = *d.ContactValue
			return nil
		}); e != nil {
		sobre.Escribir(w, e)
		return
	}
	textos, err := s.textosPublicados(ctx)
	if err != nil {
		s.fallo(w, r, "no se pudieron leer los textos de la plataforma", err)
		return
	}
	conDocumento, err := s.q.AccountsWithDocumentByEmail(ctx, correo)
	if err != nil {
		s.fallo(w, r, "no se pudo buscar el correo", err)
		return
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"registrationToken": permiso, "legalTexts": textos, "hasDocumentAccount": conDocumento})
}

// completarRegistro atiende POST /api/v1/register/complete: crea la cuenta, deja la constancia de los textos, confía en este equipo (acaba de
// pasar un código) y abre la sesión.
func (s *Servicio) completarRegistro(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	var cuerpo struct {
		RegistrationToken string       `json:"registrationToken"`
		FirstNames        string       `json:"firstNames"`
		LastNames         string       `json:"lastNames"`
		Password          string       `json:"password"`
		Adult             bool         `json:"adult"`
		Acceptances       []Aceptacion `json:"acceptances"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	abierto, err := s.registroAbierto(ctx)
	if err != nil {
		s.fallo(w, r, "no se pudo saber si el registro está abierto", err)
		return
	}
	if !abierto {
		sobre.Escribir(w, ErrRegistroCerrado)
		return
	}
	nombres, apellidos := unaLinea(cuerpo.FirstNames, 150), unaLinea(cuerpo.LastNames, 150)
	if nombres == "" {
		sobre.Escribir(w, ErrNombreRequerido)
		return
	}
	if !cuerpo.Adult {
		sobre.Escribir(w, ErrMayorDeEdad)
		return
	}
	if err := ValidarClave(cuerpo.Password, Documento{}); err != nil {
		sobre.Escribir(w, sobre.Nuevo(http.StatusUnprocessableEntity, "Canal.Clave.Debil", err.Error()))
		return
	}
	textos, err := s.textosPublicados(ctx)
	if err != nil {
		s.fallo(w, r, "no se pudieron leer los textos de la plataforma", err)
		return
	}
	for _, t := range textos {
		if !aceptado(cuerpo.Acceptances, t) {
			sobre.Escribir(w, ErrTextosDesactualizados.ConDatos(map[string]any{"legalTexts": textos}))
			return
		}
	}
	hash, err := HashDeClave(cuerpo.Password)
	if err != nil {
		s.fallo(w, r, "no se pudo calcular el hash de la clave", err)
		return
	}
	credencial, hashCredencial, err := NuevoSecreto()
	if err != nil {
		s.fallo(w, r, "no se pudo generar la credencial de dispositivo", err)
		return
	}
	cuenta := gen.Account{ID: nuevoID(), Status: cuentaActiva}
	cctx := contexto.ConActor(contexto.ConCuenta(ctx, cuenta.ID), contexto.ActorAsociado)
	var resp RespuestaDeSesion
	if err := s.enTransaccion(cctx, func(q *gen.Queries, tx pgx.Tx) error {
		d, e := s.tomarPermiso(cctx, q, cuerpo.RegistrationToken, propositoRegistro)
		if e != nil {
			return e
		}
		if d.ContactValue == nil {
			return ErrPermisoVencido
		}
		ingreso, err := correoParaIngresar(cctx, q, cuenta, d.ContactValue)
		if err != nil {
			return err
		}
		if ingreso == nil {
			return ErrCorreoEnUso
		}
		ahora := s.ahora()
		if err := q.InsertAccount(cctx, gen.InsertAccountParams{ID: cuenta.ID, FirstNames: nombres, LastNames: apellidos, Email: ingreso,
			LoginEmail: ingreso, PasswordHash: hash, ActivatedAt: ahora, AdultDeclaredAt: &ahora}); err != nil {
			return err
		}
		if err := s.anotarAceptaciones(cctx, q, cuenta.ID, nil, textos, ahora); err != nil {
			return err
		}
		dispositivo, err := s.nuevoDispositivo(cctx, q, r, cuenta.ID, hashCredencial, ahora)
		if err != nil {
			return err
		}
		if err := q.UseGrant(cctx, gen.UseGrantParams{ID: d.ID, At: ahora}); err != nil {
			return err
		}
		if resp, err = s.abrirSesion(cctx, q, w, r, cuenta, dispositivo); err != nil {
			return err
		}
		return s.o.Auditoria.EnTransaccion(tx).Registrar(cctx, "Canal.Cuenta.Registrada", cuenta.ID.String(), map[string]any{"textos": textos2(textos)})
	}); err != nil {
		escribirError(w, s, r, siElCorreoSeTomo(err))
		return
	}
	s.entregarCredencialDeDispositivo(w, r, &resp, credencial)
	sobre.JSON(w, http.StatusCreated, resp)
}

// siElCorreoSeTomo traduce el choque de dos personas que confirman el mismo correo a la vez: la segunda sabe qué pasó.
func siElCorreoSeTomo(err error) error {
	var pg *pgconn.PgError
	if errors.As(err, &pg) && pg.ConstraintName == "uk_accounts_login_email" {
		return ErrCorreoEnUso
	}
	return err
}

// unaLinea limpia un nombre: sin caracteres de control, sin espacios de más y con su largo en letras.
func unaLinea(s string, maximo int) string {
	s = strings.Join(strings.Fields(strings.Map(func(r rune) rune {
		if r < ' ' || r == 0x7f {
			return ' '
		}
		return r
	}, strings.ToValidUTF8(s, ""))), " ")
	if letras := []rune(s); len(letras) > maximo {
		s = strings.TrimSpace(string(letras[:maximo]))
	}
	return s
}
