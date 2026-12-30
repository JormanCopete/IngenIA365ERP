package identidad

import (
	"errors"
	"net/http"
	"strings"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/mensajeria"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Ligar el documento a una cuenta que nació con el correo (feature 039, FR-007; research R14). Es el recorrido de la activación: el código va al
// contacto que la entidad tiene de la persona, no al de la cuenta, y se aceptan los textos de la entidad. Escribir el documento de otro no
// alcanza.

// ErrDocumentoYaLigado: la cuenta ya tiene documento.
var ErrDocumentoYaLigado = sobre.Nuevo(http.StatusConflict, "Canal.Documento.YaLigado", "Tu cuenta ya tiene un documento ligado.")

// iniciarLigar atiende POST /api/v1/me/document/start.
func (s *Servicio) iniciarLigar(w http.ResponseWriter, r *http.Request) {
	inicio := time.Now()
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	var cuerpo struct {
		DocumentType   string `json:"documentType"`
		DocumentNumber string `json:"documentNumber"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	if activa.Documento.Tiene() {
		sobre.Escribir(w, ErrDocumentoYaLigado)
		return
	}
	defer s.igualar(ctx, inicio)
	s.empezarConDocumento(w, r, cuerpo.DocumentType, cuerpo.DocumentNumber, propositoLigar, &activa.CuentaID)
}

// verificarLigar atiende POST /api/v1/me/document/verify. Si el documento ya tiene su cuenta, lo dice: lo que sigue es unirlas.
func (s *Servicio) verificarLigar(w http.ResponseWriter, r *http.Request) {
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
	if !s.esDeLaSesion(ctx, cuerpo.ChallengeID) {
		sobre.Escribir(w, ErrDesafioVencido)
		return
	}
	permiso, hash, err := NuevoSecreto()
	if err != nil {
		s.fallo(w, r, "no se pudo generar el permiso", err)
		return
	}
	var desafio gen.OtpChallenge
	if e := s.verificarCodigo(ctx, cuerpo.ChallengeID, strings.TrimSpace(cuerpo.Code), propositoLigar, hash,
		func(_ *gen.Queries, _ pgx.Tx, d gen.OtpChallenge) error { desafio = d; return nil }); e != nil {
		sobre.Escribir(w, e)
		return
	}
	s.responderDocumentoVerificado(w, r, desafio, "linkToken", permiso)
}

// completarLigar atiende POST /api/v1/me/document/complete: la cuenta queda con el documento y los nombres que tiene la entidad.
func (s *Servicio) completarLigar(w http.ResponseWriter, r *http.Request) {
	ctx := r.Context()
	activa, _ := SesionDe(ctx)
	var cuerpo struct {
		LinkToken   string       `json:"linkToken"`
		Acceptances []Aceptacion `json:"acceptances"`
	}
	if e := leer(w, r, &cuerpo); e != nil {
		sobre.Escribir(w, e)
		return
	}
	var previo gen.OtpChallenge
	if err := s.enTransaccion(ctx, func(q *gen.Queries, _ pgx.Tx) error {
		d, e := s.tomarPermiso(ctx, q, cuerpo.LinkToken, propositoLigar)
		if e != nil {
			return e
		}
		previo = d
		return nil
	}); err != nil {
		escribirError(w, s, r, err)
		return
	}
	if previo.AccountID == nil || *previo.AccountID != activa.CuentaID {
		sobre.Escribir(w, ErrPermisoVencido)
		return
	}
	comprobado, err := s.comprobarDocumento(ctx, previo, cuerpo.Acceptances)
	if err != nil {
		escribirError(w, s, r, err)
		return
	}
	var correo *string
	if err := s.enTransaccion(ctx, func(q *gen.Queries, tx pgx.Tx) error {
		d, e := s.tomarPermiso(ctx, q, cuerpo.LinkToken, propositoLigar)
		if e != nil {
			return e
		}
		cuenta, err := q.LockAccount(ctx, activa.CuentaID)
		if err != nil {
			return err
		}
		if cuenta.DocumentType != nil {
			return ErrDocumentoYaLigado
		}
		correo = cuenta.Email
		if _, err := q.GetAccountByDocument(ctx, gen.GetAccountByDocumentParams{DocumentType: d.DocumentType, DocumentNumber: d.DocumentNumber}); err == nil {
			return ErrCuentaExistente
		} else if !errors.Is(err, pgx.ErrNoRows) {
			return err
		}
		ahora := s.ahora()
		if err := q.UseGrant(ctx, gen.UseGrantParams{ID: d.ID, At: ahora}); err != nil {
			return err
		}
		if n, err := q.LinkAccountDocument(ctx, gen.LinkAccountDocumentParams{ID: cuenta.ID, DocumentType: d.DocumentType, DocumentNumber: d.DocumentNumber,
			ValidatingTenantID: &comprobado.coop.ID, FirstNames: comprobado.nombres, LastNames: comprobado.apellidos, Email: comprobado.correo,
			Mobile: comprobado.celular}); err != nil {
			return err
		} else if n == 0 {
			return ErrDocumentoYaLigado
		}
		if err := s.anotarAceptaciones(ctx, q, cuenta.ID, &comprobado.coop.ID, comprobado.textos, ahora); err != nil {
			return err
		}
		auditado := contexto.ConCooperativa(ctx, contexto.Cooperativa{ID: comprobado.coop.ID, PublicID: comprobado.coop.TenantPublicID})
		return s.o.Auditoria.EnTransaccion(tx).Registrar(auditado, "Canal.Cuenta.DocumentoLigado", cuenta.ID.String(), map[string]any{
			"canalDelCodigo": *d.Channel, "textos": textos2(comprobado.textos),
		})
	}); err != nil {
		escribirError(w, s, r, err)
		return
	}
	if correo != nil {
		s.avisar(ctx, mensajeria.AvisoDeDocumentoLigado(*correo, comprobado.coop.DisplayName))
	}
	w.WriteHeader(http.StatusNoContent)
}
