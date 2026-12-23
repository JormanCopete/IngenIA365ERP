package identidad

import (
	"context"
	"crypto/sha256"
	"errors"
	"net/http"
	"strings"

	"github.com/jackc/pgx/v5"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Con qué ingresa una persona (feature 039, FR-006, FR-009; research R11): su documento o su correo confirmado. Cada uno tiene su propia llave
// en el freno y en los límites: con una común, bloquear uno y mirar el otro diría que son de la misma persona.

// ErrCorreoInvalido: lo escrito no tiene forma de correo.
var ErrCorreoInvalido = sobre.Nuevo(http.StatusUnprocessableEntity, "Canal.Correo.Invalido", "Revisa el correo: debe tener la forma nombre@dominio.com.")

// Identificacion es la parte del cuerpo de las rutas de ingreso que dice quién es: el documento o el correo.
type Identificacion struct {
	DocumentType   string `json:"documentType"`
	DocumentNumber string `json:"documentNumber"`
	Email          string `json:"email"`
}

type identificador struct {
	doc    Documento
	correo string
	valido bool
	llave  []byte
}

func (i Identificacion) leer() identificador {
	if strings.TrimSpace(i.Email) != "" {
		correo, _, ok := normalizarContacto("email", i.Email)
		if !ok || !esASCII(correo) {
			return identificador{llave: LlaveDeTexto("email", i.Email)}
		}
		return identificador{correo: correo, valido: true, llave: LlaveDeCorreo(correo)}
	}
	doc, ok := NormalizarDocumento(i.DocumentType, i.DocumentNumber)
	if !ok {
		return identificador{llave: LlaveDeTexto(i.DocumentType, i.DocumentNumber)}
	}
	return identificador{doc: doc, valido: true, llave: doc.Llave()}
}

// invalido es el error de una identificación que no sirve.
func (i Identificacion) invalido() *sobre.Error {
	if strings.TrimSpace(i.Email) != "" {
		return ErrCorreoInvalido
	}
	return ErrDocumentoInvalido
}

// cuentaDe busca la cuenta del identificador; existe = false si no hay ninguna.
func (s *Servicio) cuentaDe(ctx context.Context, i identificador) (cuenta gen.Account, existe bool, err error) {
	if !i.valido {
		return gen.Account{}, false, nil
	}
	if i.correo != "" {
		cuenta, err = s.q.GetAccountByLoginEmail(ctx, &i.correo)
	} else {
		cuenta, err = s.q.GetAccountByDocument(ctx, gen.GetAccountByDocumentParams{DocumentType: &i.doc.Tipo, DocumentNumber: &i.doc.Numero})
	}
	if errors.Is(err, pgx.ErrNoRows) {
		return gen.Account{}, false, nil
	}
	return cuenta, err == nil, err
}

// LlaveDeCorreo es el SHA-256 de «email:correo», con el correo ya en minúsculas.
func LlaveDeCorreo(correo string) []byte {
	h := sha256.Sum256([]byte("email:" + correo))
	return h[:]
}

// esASCII: con otras letras, la base y el programa no siempre pasan a minúsculas igual.
func esASCII(s string) bool {
	for i := range len(s) {
		if s[i] >= 0x80 {
			return false
		}
	}
	return true
}

// documentoDe arma el documento de una cuenta; vacío si todavía no lo ligó.
func documentoDe(tipo, numero *string) Documento {
	if tipo == nil || numero == nil {
		return Documento{}
	}
	return Documento{Tipo: *tipo, Numero: *numero}
}

// Tiene dice si hay documento.
func (d Documento) Tiene() bool { return d.Tipo != "" }

// llavesDe son todas las llaves con que la cuenta cuenta en el freno y los límites: la primera es la suya para lo que hace con sesión.
func llavesDe(c gen.Account) [][]byte {
	var llaves [][]byte
	if doc := documentoDe(c.DocumentType, c.DocumentNumber); doc.Tiene() {
		llaves = append(llaves, doc.Llave())
	}
	if c.LoginEmail != nil {
		llaves = append(llaves, LlaveDeCorreo(*c.LoginEmail))
	}
	return llaves
}

// llaveDe es la llave de la cuenta. Una cuenta viva tiene documento o correo para ingresar (ck_accounts_ingreso).
func llaveDe(c gen.Account) []byte {
	if llaves := llavesDe(c); len(llaves) > 0 {
		return llaves[0]
	}
	return LlaveDeTexto("cuenta", c.ID.String())
}

// correoParaIngresar es el correo confirmado con que la cuenta puede ingresar; nil si no sirve o ya es de otra: esa persona sigue entrando con
// su documento.
func correoParaIngresar(ctx context.Context, q *gen.Queries, cuenta gen.Account, correo *string) (*string, error) {
	if correo == nil {
		return nil, nil
	}
	valor, _, ok := normalizarContacto("email", *correo)
	if !ok || !strings.EqualFold(valor, *correo) || !esASCII(valor) {
		return nil, nil
	}
	ocupado, err := q.LoginEmailTaken(ctx, gen.LoginEmailTakenParams{LoginEmail: &valor, ID: cuenta.ID})
	if err != nil || ocupado {
		return nil, err
	}
	return &valor, nil
}
