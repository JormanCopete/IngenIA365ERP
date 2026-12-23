package finanzas

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"log/slog"
	"net/http"
	"slices"
	"strings"
	"time"
	"unicode"
	"unicode/utf8"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/avisos"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Errores de estas rutas.
var (
	ErrNoExiste = sobre.Nuevo(http.StatusNotFound, "Canal.Finanzas.NoExiste", "No encontramos lo que buscas. Puede que ya lo hayas quitado.")
	errPeticion = sobre.Nuevo(http.StatusBadRequest, "Canal.Peticion.Invalida", "La información enviada no es válida. Revísala e inténtalo de nuevo.")
)

func invalido(campo, mensaje string) *sobre.Error {
	return sobre.Nuevo(http.StatusUnprocessableEntity, "Canal.Finanzas.Invalido", mensaje).ConDatos(map[string]string{"campo": campo})
}

func enUso(mensaje string) *sobre.Error {
	return sobre.Nuevo(http.StatusConflict, "Canal.Finanzas.EnUso", mensaje)
}

func tope(mensaje string) *sobre.Error {
	return sobre.Nuevo(http.StatusConflict, "Canal.Finanzas.Tope", mensaje)
}

// Opciones del servicio.
type Opciones struct {
	Pool *pgxpool.Pool
	// Encolador de los avisos (presupuesto y recordatorios).
	Encolador avisos.Encolador
	// Encendida dice si la plataforma ofrece «Mis finanzas»: apagada, los recurrentes esperan.
	Encendida func(ctx context.Context) (bool, error)
	Logger    *slog.Logger
	Publico   string // https://{host}
	Ahora     func() time.Time
}

// Servicio de «Mis finanzas».
type Servicio struct {
	o Opciones
	q *gen.Queries
}

// Nuevo crea el servicio.
func Nuevo(o Opciones) *Servicio {
	if o.Logger == nil {
		o.Logger = slog.Default()
	}
	if o.Ahora == nil {
		o.Ahora = time.Now
	}
	return &Servicio{o: o, q: gen.New(o.Pool)}
}

func (s *Servicio) ahora() time.Time { return s.o.Ahora().UTC() }
func (s *Servicio) hoy() time.Time   { return HoyEnColombia(s.o.Ahora()) }

// cambiar corre un cambio con la fila de la cuenta tomada. Una cuenta que ya no está activa no cambia nada.
func (s *Servicio) cambiar(ctx context.Context, cuenta uuid.UUID, fn func(q *gen.Queries, tx pgx.Tx) error) error {
	tx, err := s.o.Pool.Begin(ctx)
	if err != nil {
		return err
	}
	defer func() { _ = tx.Rollback(ctx) }()
	q := s.q.WithTx(tx)
	a, err := q.LockAccount(ctx, cuenta)
	if err != nil {
		return err
	}
	if a.Status != "active" {
		return ErrNoExiste
	}
	if err := fn(q, tx); err != nil {
		return err
	}
	return tx.Commit(ctx)
}

// --------------------------------------------------------------------------------------------------- entrada --

const maximoCuerpo = 16 << 10

func leer(w http.ResponseWriter, r *http.Request, destino any) *sobre.Error {
	if !strings.HasPrefix(strings.ToLower(r.Header.Get("Content-Type")), "application/json") {
		return errPeticion
	}
	d := json.NewDecoder(http.MaxBytesReader(w, r.Body, maximoCuerpo))
	if d.Decode(destino) != nil {
		return errPeticion
	}
	if _, err := d.Token(); !errors.Is(err, io.EOF) {
		return errPeticion
	}
	return nil
}

func (s *Servicio) responderError(w http.ResponseWriter, r *http.Request, que string, err error) {
	var e *sobre.Error
	if errors.As(err, &e) {
		sobre.Escribir(w, e)
		return
	}
	s.o.Logger.ErrorContext(r.Context(), que, "error", err)
	sobre.Escribir(w, sobre.ErrInesperado)
}

func cuentaDe(ctx context.Context) uuid.UUID {
	id, _ := contexto.Cuenta(ctx)
	return id
}

// idDe lee el identificador que puso la app. Uno que no es un UUID no existe.
func idDe(r *http.Request) (uuid.UUID, *sobre.Error) {
	id, err := uuid.Parse(r.PathValue("id"))
	if err != nil || id == uuid.Nil {
		return uuid.Nil, ErrNoExiste
	}
	return id, nil
}

// texto limpia lo que escribió la persona: una línea, sin caracteres de control y con su largo.
func texto(s string, maximo int) (string, bool) {
	if !utf8.ValidString(s) {
		return "", false
	}
	s = strings.Join(strings.FieldsFunc(s, func(r rune) bool { return unicode.IsSpace(r) || unicode.IsControl(r) }), " ")
	return s, utf8.RuneCountInString(s) <= maximo
}

func nombreValido(s string, maximo int) (string, *sobre.Error) {
	n, ok := texto(s, maximo)
	if n == "" {
		return "", invalido("name", "Escribe un nombre.")
	}
	if !ok {
		return "", invalido("name", "El nombre es demasiado largo.")
	}
	return n, nil
}

// movimientoPedido es lo que comparten un movimiento y uno que se repite.
type movimientoPedido struct {
	Clase     string     `json:"kind"`
	Valor     int64      `json:"amount"`
	Cuenta    uuid.UUID  `json:"accountId"`
	Destino   *uuid.UUID `json:"toAccountId"`
	Categoria *uuid.UUID `json:"categoryId"`
	Nota      string     `json:"note"`
}

// usados son la cuenta, el destino y la categoría que ya tenía lo que se está cambiando: seguir en una archivada se puede; pasarse a una, no.
type usados struct{ cuenta, destino, categoria *uuid.UUID }

func (u usados) ya(a, b *uuid.UUID) bool { return a != nil && b != nil && *a == *b }

// validar comprueba el movimiento contra las cuentas y categorías de la persona.
func (m *movimientoPedido) validar(ctx context.Context, q *gen.Queries, cuenta uuid.UUID, antes usados) error {
	if !slices.Contains([]string{Ingreso, Gasto, Traslado}, m.Clase) {
		return invalido("kind", "Escoge si es un ingreso, un gasto o un traslado.")
	}
	if m.Valor < 1 || m.Valor > ValorMaximo {
		return invalido("amount", "Escribe un valor mayor que cero.")
	}
	nota, ok := texto(m.Nota, largoDeNota)
	if !ok {
		return invalido("note", "La nota es demasiado larga.")
	}
	m.Nota = nota
	if err := cuentaUtil(ctx, q, cuenta, m.Cuenta, "accountId", antes.ya(antes.cuenta, &m.Cuenta)); err != nil {
		return err
	}
	if m.Clase == Traslado {
		m.Categoria = nil
		if m.Destino == nil || *m.Destino == m.Cuenta {
			return invalido("toAccountId", "Escoge a qué cuenta pasa el dinero.")
		}
		return cuentaUtil(ctx, q, cuenta, *m.Destino, "toAccountId", antes.ya(antes.destino, m.Destino))
	}
	m.Destino = nil
	if m.Categoria == nil {
		return invalido("categoryId", "Escoge una categoría.")
	}
	c, err := q.GetFinCategory(ctx, gen.GetFinCategoryParams{AccountID: cuenta, ID: *m.Categoria})
	if errors.Is(err, pgx.ErrNoRows) || (err == nil && c.Kind != m.Clase) {
		return invalido("categoryId", "Escoge una categoría de la lista.")
	}
	if err != nil {
		return err
	}
	if c.ArchivedAt != nil && !antes.ya(antes.categoria, m.Categoria) {
		return invalido("categoryId", "Esa categoría está archivada. Escoge otra.")
	}
	return nil
}

func cuentaUtil(ctx context.Context, q *gen.Queries, cuenta, id uuid.UUID, campo string, yaEstaba bool) error {
	a, err := q.GetFinAccount(ctx, gen.GetFinAccountParams{AccountID: cuenta, ID: id})
	if errors.Is(err, pgx.ErrNoRows) {
		return invalido(campo, "Escoge una cuenta de la lista.")
	}
	if err != nil {
		return err
	}
	if a.ArchivedAt != nil && !yaEstaba {
		return invalido(campo, "Esa cuenta está archivada. Escoge otra.")
	}
	return nil
}

func ptr[T any](v T) *T { return &v }
