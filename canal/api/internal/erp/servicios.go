package erp

import (
	"context"
	"fmt"
	"net/http"
	"net/url"
	"strings"
	"time"

	"github.com/google/uuid"
)

// Feature 033, I5: el pago de servicios del vehículo (radio, app y los conceptos de recaudo) desde la app. El catálogo lo
// arma el ERP con el cliente «Canal» de Integraciones de entrada; el pago aprobado se avisa con un renglón por servicio y el
// ERP registra un registro por renglón (facturación o recaudo), cada uno con su identificador {referencia}-{n}.

// PrefijoDeServicio es el de la clave de un renglón de servicio: SERVICE:{F|R}:{código}:{vehículo}.
const PrefijoDeServicio = "SERVICE:"

// EsClaveDeServicio dice si la clave es de un servicio del vehículo (un pago aparte de créditos, aportes y facturas).
func EsClaveDeServicio(clave string) bool { return strings.HasPrefix(clave, PrefijoDeServicio) }

// ClaveDeServicio arma la clave: tipo F (facturación) o R (recaudo); el vehículo puede ir vacío sólo en recaudo.
func ClaveDeServicio(tipo, codigo, vehiculo string) string {
	letra := "F"
	if tipo == TipoRecaudo {
		letra = "R"
	}
	return PrefijoDeServicio + letra + ":" + strings.ToUpper(strings.TrimSpace(codigo)) + ":" + strings.TrimSpace(vehiculo)
}

// LeerClaveDeServicio separa la clave en tipo, código y vehículo; ok es falso si no tiene la forma.
func LeerClaveDeServicio(clave string) (tipo, codigo, vehiculo string, ok bool) {
	if !EsClaveDeServicio(clave) {
		return "", "", "", false
	}
	partes := strings.SplitN(strings.TrimPrefix(clave, PrefijoDeServicio), ":", 3)
	if len(partes) != 3 || partes[1] == "" {
		return "", "", "", false
	}
	switch partes[0] {
	case "F":
		tipo = TipoFacturacion
		if partes[2] == "" {
			return "", "", "", false
		}
	case "R":
		tipo = TipoRecaudo
	default:
		return "", "", "", false
	}
	return tipo, partes[1], partes[2], true
}

// Tipos de registro del ERP.
const (
	TipoFacturacion = "Facturacion"
	TipoRecaudo     = "Recaudo"
)

// CatalogoDeServicios es la respuesta de GET /tenants/{t}/people/{p}/service-catalog.
type CatalogoDeServicios struct {
	Vehiculos []VehiculoDelCatalogo `json:"vehiculos"`
	Servicios []ServicioDelCatalogo `json:"servicios"`
	// Destino es el del concepto publicado «Servicios del vehículo»; nil: la cooperativa no publicó el pago de servicios.
	Destino *Destino `json:"destino"`
}

// VehiculoDelCatalogo es un vehículo vivo del que la persona es propietaria, con el precio de cada servicio de
// facturación: el pactado de la suscripción o el de la lista de la cooperativa, con impuestos. Sin precio no se puede pagar.
type VehiculoDelCatalogo struct {
	Placa              string             `json:"placa"`
	NumeroInterno      string             `json:"numeroInterno"`
	Lateral            *string            `json:"lateral"`
	PreciosPorServicio map[string]float64 `json:"preciosPorServicio"`
	// Combos son los servicios que juntos cuestan menos para este vehículo (la promoción «Precio de paquete» del ERP).
	Combos []ComboDelCatalogo `json:"combos"`
}

// SeparadorDeCombo une los códigos de un combo en la clave de su renglón: SERVICE:F:APP+RADIO:ABC123.
const SeparadorDeCombo = "+"

// ComboDelCatalogo es un combo: se paga en un solo renglón, por su precio, y sale en una sola factura con el descuento.
type ComboDelCatalogo struct {
	Codigo       string   `json:"codigo"`
	Nombre       string   `json:"nombre"`
	Codigos      []string `json:"codigos"`
	PrecioNormal float64  `json:"precioNormal"`
	Precio       float64  `json:"precio"`
}

// ServicioDelCatalogo es un servicio (facturación) o un concepto (recaudo) que la app puede cobrar.
type ServicioDelCatalogo struct {
	Codigo      string   `json:"codigo"`
	Tipo        string   `json:"tipo"`
	Nombre      string   `json:"nombre"`
	ValorMaximo *float64 `json:"valorMaximo"`
}

// RenglonDeServicio es un renglón del aviso de un pago de servicios.
type RenglonDeServicio struct {
	Clave string `json:"conceptKey"`
	Valor int64  `json:"amount"`
}

// AvisoDePagoDeServicios es el cuerpo de POST /tenants/{t}/people/{p}/service-payment-notices.
type AvisoDePagoDeServicios struct {
	Referencia   string              `json:"reference"`
	Total        int64               `json:"total"`
	Aprobado     time.Time           `json:"approvedAt"`
	Autorizacion string              `json:"authorization,omitempty"`
	Items        []RenglonDeServicio `json:"items"`
}

// AcuseDeServicio es lo que responde el ERP por cada registro (el transactionId es {referencia}-{n}).
type AcuseDeServicio struct {
	Transaccion string `json:"transactionId"`
	Estado      string `json:"estado"`
	Consulta    string `json:"consulta"`
	Nueva       bool   `json:"nueva"`
}

// CatalogoDeServicios pide al ERP lo que la persona puede pagar como servicios del vehículo.
func (c *Cliente) CatalogoDeServicios(ctx context.Context, cooperativa, persona uuid.UUID) (CatalogoDeServicios, error) {
	var r CatalogoDeServicios
	ruta := fmt.Sprintf("/tenants/%s/people/%s/service-catalog", cooperativa, persona)
	err := c.Hacer(ctx, http.MethodGet, cooperativa.String(), ruta, nil, &r)
	return r, err
}

// AvisarPagoDeServicios avisa al ERP un pago de servicios aprobado. Es idempotente por referencia: repetirlo devuelve los mismos acuses.
func (c *Cliente) AvisarPagoDeServicios(ctx context.Context, cooperativa, persona uuid.UUID, a AvisoDePagoDeServicios) ([]AcuseDeServicio, error) {
	var r []AcuseDeServicio
	ruta := fmt.Sprintf("/tenants/%s/people/%s/service-payment-notices", cooperativa, persona)
	err := c.Hacer(ctx, http.MethodPost, cooperativa.String(), ruta, a, &r)
	return r, err
}

// EstadoDeServicio es la vista pública de un registro (GET /tenants/{t}/people/{p}/service-payments/{id}).
type EstadoDeServicio struct {
	Transaccion string  `json:"transactionId"`
	Tipo        string  `json:"tipo"`
	Estado      string  `json:"estado"`
	Motivo      *string `json:"motivo"`
}

// EstadoDePagoDeServicio consulta un registro de un pago de servicios de la persona.
func (c *Cliente) EstadoDePagoDeServicio(ctx context.Context, cooperativa, persona uuid.UUID, transaccion string) (EstadoDeServicio, error) {
	var r EstadoDeServicio
	ruta := fmt.Sprintf("/tenants/%s/people/%s/service-payments/%s", cooperativa, persona, url.PathEscape(transaccion))
	err := c.Hacer(ctx, http.MethodGet, cooperativa.String(), ruta, nil, &r)
	return r, err
}
