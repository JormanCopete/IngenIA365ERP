package identidad

import (
	"context"
	"net/http"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Los textos de la plataforma (feature 039, FR-005; research R13): de los datos de la zona personal responde IngenIA365, no una entidad. Los
// publica el maestro en el ERP y aquí queda el vigente de cada tipo.

var (
	ErrTextosPorAceptar = sobre.Nuevo(http.StatusForbidden, "Canal.Textos.PorAceptar",
		"Para usar esto, lee y acepta los términos y la política de datos de Cuenta365.")
	ErrMayorDeEdad = sobre.Nuevo(http.StatusUnprocessableEntity, "Canal.Registro.MayorDeEdad",
		"Esto es para mayores de 18 años. Confirma que lo eres para continuar.")
)

// textosDeLaPlataforma atiende GET /api/v1/platform/legal, sin ingresar: se leen antes de crear la cuenta.
func (s *Servicio) textosDeLaPlataforma(w http.ResponseWriter, r *http.Request) {
	textos, err := s.textosPublicados(r.Context())
	if err != nil {
		s.fallo(w, r, "no se pudieron leer los textos de la plataforma", err)
		return
	}
	sobre.JSON(w, http.StatusOK, map[string]any{"legalTexts": textos})
}

func (s *Servicio) textosPublicados(ctx context.Context) ([]TextoParaAceptar, error) {
	filas, err := s.q.ListPlatformLegalTexts(ctx)
	if err != nil {
		return nil, err
	}
	textos := make([]TextoParaAceptar, 0, len(filas))
	for _, f := range filas {
		textos = append(textos, TextoParaAceptar{Kind: f.Kind, Version: int(f.Version), Content: f.Content})
	}
	return textos, nil
}

// estadoDeLosTextos: lo que le falta a la persona para usar la zona personal.
type estadoDeLosTextos struct {
	Pending       []TextoParaAceptar `json:"pending"`
	AdultDeclared bool               `json:"adultDeclared"`
}

func (s *Servicio) textosPendientes(ctx context.Context, q *gen.Queries, cuenta uuid.UUID) (estadoDeLosTextos, error) {
	e := estadoDeLosTextos{Pending: []TextoParaAceptar{}}
	filas, err := q.PendingPlatformTexts(ctx, cuenta)
	if err != nil {
		return e, err
	}
	for _, f := range filas {
		e.Pending = append(e.Pending, TextoParaAceptar{Kind: f.Kind, Version: int(f.Version), Content: f.Content})
	}
	a, err := q.GetAccount(ctx, cuenta)
	e.AdultDeclared = a.AdultDeclaredAt != nil
	return e, err
}

// misTextos atiende GET /api/v1/me/legal.
func (s *Servicio) misTextos(w http.ResponseWriter, r *http.Request) {
	activa, _ := SesionDe(r.Context())
	estado, err := s.textosPendientes(r.Context(), s.q, activa.CuentaID)
	if err != nil {
		s.fallo(w, r, "no se pudieron leer los textos por aceptar", err)
		return
	}
	sobre.JSON(w, http.StatusOK, estado)
}

// aceptarTextos atiende POST /api/v1/me/legal: la constancia de cada texto y, si no lo había dicho, de que es mayor de edad.
func (s *Servicio) aceptarTextos(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	var cuerpo struct {
		Acceptances []Aceptacion `json:"acceptances"`
		Adult       bool         `json:"adult"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	var estado estadoDeLosTextos
	if err := s.enTransaccion(ctx, func(q *gen.Queries, tx pgx.Tx) error {
		if _, err := q.LockAccount(ctx, activa.CuentaID); err != nil {
			return err
		}
		falta, err := s.textosPendientes(ctx, q, activa.CuentaID)
		if err != nil {
			return err
		}
		for _, t := range falta.Pending {
			if !aceptado(cuerpo.Acceptances, t) {
				return ErrTextosDesactualizados.ConDatos(map[string]any{"legalTexts": falta.Pending})
			}
		}
		if !falta.AdultDeclared && !cuerpo.Adult {
			return ErrMayorDeEdad
		}
		ahora := s.ahora()
		if err := s.anotarAceptaciones(ctx, q, activa.CuentaID, nil, falta.Pending, ahora); err != nil {
			return err
		}
		if err := q.DeclareAdult(ctx, gen.DeclareAdultParams{ID: activa.CuentaID, At: ahora}); err != nil {
			return err
		}
		estado = estadoDeLosTextos{Pending: []TextoParaAceptar{}, AdultDeclared: true}
		return s.o.Auditoria.EnTransaccion(tx).Registrar(ctx, "Canal.Textos.Aceptados", activa.CuentaID.String(),
			map[string]any{"textos": textos2(falta.Pending)})
	}); err != nil {
		escribirError(w, s, r, err)
		return
	}
	sobre.JSON(w, http.StatusOK, estado)
}
