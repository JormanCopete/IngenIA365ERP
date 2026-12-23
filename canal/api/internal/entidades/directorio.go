package entidades

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"log/slog"
	"net/http"
	"regexp"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
	"github.com/riverqueue/river"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/erp"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/opciones"
)

// FuenteDeCooperativas es lo que el directorio necesita del ERP (lo cumple *erp.Cliente).
type FuenteDeCooperativas interface {
	ListarCooperativas(ctx context.Context) ([]erp.Cooperativa, error)
	Plataforma(ctx context.Context) (erp.Plataforma, error)
	Logo(ctx context.Context, cooperativa uuid.UUID) ([]byte, error)
}

// TamanoMaximoDelLogo es lo que se guarda de un logotipo; uno más pesado se vería tarde en un celular.
const TamanoMaximoDelLogo = 1 << 20

var codigoValido = regexp.MustCompile(`^[A-Z]{3}$`)

// Directorio mantiene la tabla tenants al día con lo que lista el ERP: las que aparecen se crean o se actualizan;
// las que dejan de aparecer (canal apagado) quedan inhabilitadas, nunca se borran.
type Directorio struct {
	q      *gen.Queries
	fuente FuenteDeCooperativas
	logger *slog.Logger
	ahora  func() time.Time
}

// NuevoDirectorio crea el directorio.
func NuevoDirectorio(q *gen.Queries, fuente FuenteDeCooperativas, logger *slog.Logger) *Directorio {
	if logger == nil {
		logger = slog.Default()
	}
	return &Directorio{q: q, fuente: fuente, logger: logger, ahora: time.Now}
}

// Resultado de una sincronización.
type Resultado struct {
	Vigentes      int
	Inhabilitadas int
	Omitidas      int
}

// Sincronizar trae el directorio del ERP y lo refleja en la base del canal. Si el ERP no responde, no toca nada:
// una caída del ERP no debe apagar el canal de todas las cooperativas.
func (d *Directorio) Sincronizar(ctx context.Context) (Resultado, error) {
	cooperativas, err := d.fuente.ListarCooperativas(ctx)
	if err != nil {
		return Resultado{}, fmt.Errorf("entidades: traer el directorio del ERP: %w", err)
	}

	ahora := d.ahora().UTC()
	var res Resultado
	listadas := make([]uuid.UUID, 0, len(cooperativas))
	for _, c := range cooperativas {
		if c.ChannelCode == nil || !codigoValido.MatchString(*c.ChannelCode) {
			// Sin código no hay referencias de pago posibles (R12): la cooperativa no se publica hasta tenerlo.
			d.logger.WarnContext(ctx, "cooperativa sin código de canal; se omite del directorio", "cooperativa", c.TenantPublicID)
			res.Omitidas++
			continue
		}
		versionDelLogo := c.Brand.LogoVersion
		c.Brand.LogoVersion = nil // va en tenant_logos, no en la marca
		marca, err := json.Marshal(c.Brand)
		if err != nil {
			return res, fmt.Errorf("entidades: serializar la marca: %w", err)
		}
		soporte, err := json.Marshal(c.Support)
		if err != nil {
			return res, fmt.Errorf("entidades: serializar el soporte: %w", err)
		}
		ofrecidas, err := opciones.Guardar(c.Options)
		if err != nil {
			return res, fmt.Errorf("entidades: serializar las opciones: %w", err)
		}
		inactividad := c.InactivityMinutes
		if inactividad < 5 || inactividad > 15 {
			inactividad = 5
		}
		// FR-008: la sesión de pago dura 10–30 minutos; un valor fuera de rango (o un ERP anterior a T090) toma 15.
		sesionDePago := c.PaymentSessionMinutes
		if sesionDePago < 10 || sesionDePago > 30 {
			sesionDePago = 15
		}
		id, err := uuid.NewV7()
		if err != nil {
			return res, err
		}
		fila, err := d.q.UpsertTenant(ctx, gen.UpsertTenantParams{
			ID:                    id,
			TenantPublicID:        c.TenantPublicID,
			ChannelCode:           *c.ChannelCode,
			DisplayName:           c.DisplayName,
			Brand:                 marca,
			Support:               soporte,
			InactivityMinutes:     int32(inactividad),
			SmsEnabled:            c.SmsEnabled,
			PaymentSessionMinutes: int32(sesionDePago),
			RequireOtpToPay:       c.RequireOtpToPay,
			DueReminderDays:       int32(min(max(c.DueReminderDays, 0), 15)),
			Options:               ofrecidas,
			LastSyncAt:            ahora,
		})
		if err != nil {
			return res, fmt.Errorf("entidades: guardar la cooperativa %s: %w", c.TenantPublicID, err)
		}
		d.sincronizarLogo(ctx, fila, versionDelLogo)
		listadas = append(listadas, c.TenantPublicID)
		res.Vigentes++
	}

	apagadas, err := d.q.DisableTenantsNotListed(ctx, gen.DisableTenantsNotListedParams{LastSyncAt: ahora, Listed: listadas})
	if err != nil {
		return res, fmt.Errorf("entidades: inhabilitar las que el ERP ya no lista: %w", err)
	}
	res.Inhabilitadas = len(apagadas)
	for _, a := range apagadas {
		d.logger.InfoContext(ctx, "cooperativa inhabilitada en el canal: el ERP ya no la lista", "cooperativa", a)
	}
	d.sincronizarPlataforma(ctx)
	return res, nil
}

// sincronizarPlataforma trae las zonas pública y personal. Si no se puede, queda lo que había: el directorio no se detiene por un enlace.
func (d *Directorio) sincronizarPlataforma(ctx context.Context) {
	p, err := d.fuente.Plataforma(ctx)
	var delERP *erp.ErrorDelERP
	if errors.As(err, &delERP) && delERP.Estado == http.StatusNotFound {
		d.logger.InfoContext(ctx, "el ERP todavía no publica las opciones de la plataforma; se conserva lo que haya")
		return
	}
	if err != nil {
		d.logger.WarnContext(ctx, "no se pudieron traer las opciones de la plataforma; se conserva lo que haya", "error", err)
		return
	}
	for zona, lista := range map[string][]erp.Opcion{opciones.ZonaPublica: p.Public, opciones.ZonaPersonal: p.Personal} {
		if lista == nil {
			lista = []erp.Opcion{}
		}
		crudo, err := opciones.Guardar(lista)
		if err == nil {
			err = d.q.UpsertPlatformOptions(ctx, gen.UpsertPlatformOptionsParams{Zone: zona, Options: crudo})
		}
		if err != nil {
			d.logger.ErrorContext(ctx, "no se pudieron guardar las opciones de la plataforma", "zona", zona, "error", err)
		}
	}
	// Uno que el ERP dejara de mandar no se quita: la gente lo aceptó.
	for _, t := range p.LegalTexts {
		if err := d.q.UpsertPlatformLegalText(ctx, gen.UpsertPlatformLegalTextParams{Kind: t.Kind, Version: int32(t.Version), Content: t.Content,
			PublishedAt: t.PublishedAt}); err != nil {
			d.logger.ErrorContext(ctx, "no se pudo guardar un texto legal de la plataforma", "tipo", t.Kind, "version", t.Version, "error", err)
		}
	}
}

// sincronizarLogo baja el logotipo sólo cuando cambia de versión. Uno que no se puede bajar o no sirve deja el anterior: la app muestra el
// nombre de la entidad si no hay ninguno.
func (d *Directorio) sincronizarLogo(ctx context.Context, fila gen.Tenant, version *uuid.UUID) {
	guardada, err := d.q.LogoVersion(ctx, fila.ID)
	hay := err == nil
	if err != nil && !errors.Is(err, pgx.ErrNoRows) {
		d.logger.ErrorContext(ctx, "no se pudo leer la versión del logotipo", "cooperativa", fila.TenantPublicID, "error", err)
		return
	}
	if version == nil {
		if hay {
			if err := d.q.DeleteTenantLogo(ctx, fila.ID); err != nil {
				d.logger.ErrorContext(ctx, "no se pudo retirar el logotipo", "cooperativa", fila.TenantPublicID, "error", err)
			}
		}
		return
	}
	if hay && guardada == *version {
		return
	}
	imagen, err := d.fuente.Logo(ctx, fila.TenantPublicID)
	if err != nil {
		d.logger.WarnContext(ctx, "no se pudo traer el logotipo; se intenta en la siguiente sincronización", "cooperativa", fila.TenantPublicID, "error", err)
		return
	}
	// El tipo sale de los bytes, no de lo que diga la cabecera: se sirve en el mismo origen que la app.
	tipo := http.DetectContentType(imagen)
	if (tipo != "image/png" && tipo != "image/jpeg") || len(imagen) > TamanoMaximoDelLogo {
		d.logger.WarnContext(ctx, "el logotipo no sirve para la app: va en PNG o JPEG y de hasta 1 MB", "cooperativa", fila.TenantPublicID, "tipo", tipo, "bytes", len(imagen))
		return
	}
	if err := d.q.UpsertTenantLogo(ctx, gen.UpsertTenantLogoParams{TenantID: fila.ID, Version: *version, ContentType: tipo, Bytes: imagen}); err != nil {
		d.logger.ErrorContext(ctx, "no se pudo guardar el logotipo", "cooperativa", fila.TenantPublicID, "error", err)
	}
}

// ArgsSincronizarCooperativas es el trabajo periódico sync_tenants.
type ArgsSincronizarCooperativas struct{}

// Kind identifica el trabajo en River.
func (ArgsSincronizarCooperativas) Kind() string { return "sync_tenants" }

// TrabajadorDeDirectorio ejecuta sync_tenants.
type TrabajadorDeDirectorio struct {
	river.WorkerDefaults[ArgsSincronizarCooperativas]
	Directorio *Directorio
}

// Work sincroniza el directorio; un error lo reintenta River con espera creciente.
func (t *TrabajadorDeDirectorio) Work(ctx context.Context, _ *river.Job[ArgsSincronizarCooperativas]) error {
	res, err := t.Directorio.Sincronizar(ctx)
	if err != nil {
		return err
	}
	t.Directorio.logger.InfoContext(ctx, "directorio de cooperativas sincronizado",
		"vigentes", res.Vigentes, "inhabilitadas", res.Inhabilitadas, "omitidas", res.Omitidas)
	return nil
}
