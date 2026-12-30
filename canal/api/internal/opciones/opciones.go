// Package opciones: qué ofrece cada entidad en la app (feature 039, M1; FR-013 a FR-021). El ERP decide y publica la lista ya resuelta;
// aquí se guarda, se muestra y se hace cumplir. Una opción apagada no sólo desaparece del menú: su ruta también se niega.
package opciones

import (
	"context"
	"encoding/json"
	"fmt"
	"net/http"
	"net/url"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/contexto"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/erp"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Códigos del catálogo que tienen rutas en el servicio (los mismos de CatalogoDeOpciones en el ERP).
const (
	Productos            = "products"
	Pagar                = "pay"
	Pagos                = "payments"
	Documentos           = "documents"
	Credito              = "credit"
	ServiciosDelVehiculo = "vehicle-services"
	// MisFinanzas es de la plataforma, no de una entidad (feature 039).
	MisFinanzas = "finances"
)

// Tipos de opción.
const (
	DelSistema = "System"
	Enlace     = "Link"
	Pagina     = "Page"
)

// ErrNoDisponible: la entidad apagó la opción (o nunca la tuvo).
var ErrNoDisponible = sobre.Nuevo(http.StatusForbidden, "Canal.Opcion.NoDisponible", "Esta opción no está disponible en tu entidad.")

// DeSiempre son las seis que la app ofrecía antes de que se pudieran configurar: valen mientras el ERP no mande la lista, para que
// desplegar el servicio antes que el ERP no le quite nada a nadie.
func DeSiempre() []erp.Opcion {
	return []erp.Opcion{
		{Code: Productos, Kind: DelSistema, Name: "Mis productos", Icon: "wallet", Quick: true},
		{Code: Pagar, Kind: DelSistema, Name: "Pagar en línea", Icon: "card", Quick: true},
		{Code: Pagos, Kind: DelSistema, Name: "Mis pagos", Icon: "receipt", Quick: true},
		{Code: Documentos, Kind: DelSistema, Name: "Extractos y certificados", Icon: "document", Quick: true},
		{Code: Credito, Kind: DelSistema, Name: "Solicitar un crédito", Icon: "coins"},
		{Code: ServiciosDelVehiculo, Kind: DelSistema, Name: "Pagar servicios del vehículo", Icon: "car"},
	}
}

// Leer interpreta tenants.options: NULL son las de siempre; una lista vacía es que la entidad apagó todo.
func Leer(crudo []byte) ([]erp.Opcion, error) {
	if crudo == nil {
		return DeSiempre(), nil
	}
	lista := []erp.Opcion{}
	if err := json.Unmarshal(crudo, &lista); err != nil {
		return nil, fmt.Errorf("opciones: leer la lista guardada: %w", err)
	}
	return lista, nil
}

// Guardar deja la lista como va a la base. nil (el ERP no la mandó) se guarda como NULL. Lo que la app no podría abrir sin riesgo —un
// enlace que no es https, una página sin texto, un tipo que no existe— no entra, aunque el ERP ya lo valida.
func Guardar(lista []erp.Opcion) ([]byte, error) {
	if lista == nil {
		return nil, nil
	}
	return json.Marshal(admisibles(lista))
}

func admisibles(lista []erp.Opcion) []erp.Opcion {
	r := make([]erp.Opcion, 0, len(lista))
	for _, o := range lista {
		if o.Code == "" || o.Name == "" {
			continue
		}
		switch o.Kind {
		case DelSistema:
			o.URL, o.Content = nil, nil
		case Enlace:
			if o.URL == nil || !enlaceValido(*o.URL) {
				continue
			}
			o.Content = nil
		case Pagina:
			if o.Content == nil || *o.Content == "" {
				continue
			}
			o.URL = nil
		default:
			continue
		}
		r = append(r, o)
	}
	return r
}

func enlaceValido(enlace string) bool {
	u, err := url.Parse(enlace)
	return err == nil && u.Scheme == "https" && u.Host != "" && u.User == nil
}

// Codigos de una lista, para el contexto de la petición.
func Codigos(lista []erp.Opcion) []string {
	r := make([]string, len(lista))
	for i, o := range lista {
		r[i] = o.Code
	}
	return r
}

// SinContenido quita el texto de las páginas: se pide aparte, cuando la persona la abre.
func SinContenido(lista []erp.Opcion) []erp.Opcion {
	r := make([]erp.Opcion, len(lista))
	for i, o := range lista {
		o.Content = nil
		r[i] = o
	}
	return r
}

// Exige devuelve el error si la entidad elegida no ofrece ninguna de esas opciones.
func Exige(ctx context.Context, codigos ...string) *sobre.Error {
	if contexto.TieneOpcion(ctx, codigos...) {
		return nil
	}
	return ErrNoDisponible
}

// Con envuelve una ruta de la entidad: sólo pasa si la entidad ofrece alguna de esas opciones. Va dentro del acotamiento de la sesión, que
// es el que deja las opciones en el contexto.
func Con(siguiente http.HandlerFunc, codigos ...string) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if e := Exige(r.Context(), codigos...); e != nil {
			sobre.Escribir(w, e)
			return
		}
		siguiente(w, r)
	})
}
