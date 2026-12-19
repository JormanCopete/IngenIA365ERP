package pagos

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"math"
	"net/http"
	"strings"

	"github.com/google/uuid"
	"github.com/riverqueue/river"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/erp"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/sobre"
)

// Feature 033, I5: el pago de servicios del vehículo. Va aparte de créditos, aportes y facturas (un intento sólo de
// servicios), se valida contra el catálogo que el ERP arma con el cliente «Canal» de Integraciones de entrada y, aprobado,
// se avisa por service-payment-notices: el ERP registra un registro por renglón —facturación o recaudo— con su propio
// identificador. El resto (pasarela, pendientes, reverso, conciliación) es el de siempre.

// TipoServicioDelVehiculo es el kind de un renglón de servicio en el intento.
const TipoServicioDelVehiculo = "VehicleService"

// LectorDeServicios da el catálogo de servicios (lo cumple *erp.Cliente).
type LectorDeServicios interface {
	CatalogoDeServicios(ctx context.Context, cooperativa, persona uuid.UUID) (erp.CatalogoDeServicios, error)
}

// AvisadorDeServicios avisa un pago de servicios aprobado (lo cumple *erp.Cliente).
type AvisadorDeServicios interface {
	AvisarPagoDeServicios(ctx context.Context, cooperativa, persona uuid.UUID, a erp.AvisoDePagoDeServicios) ([]erp.AcuseDeServicio, error)
}

// ErrServiciosAparte: un pago no mezcla servicios del vehículo con créditos, aportes o facturas.
var ErrServiciosAparte = sobre.Nuevo(http.StatusUnprocessableEntity, "Canal.Pago.ServiciosAparte",
	"Los servicios del vehículo se pagan aparte de tus créditos, aportes y facturas.")

// sonServicios dice si el pedido es de servicios: todos los renglones lo son (true), ninguno (false) o se mezclan (error).
func sonServicios(items []PedidoDeItem) (bool, *sobre.Error) {
	n := 0
	for _, i := range items {
		if erp.EsClaveDeServicio(i.Clave) {
			n++
		}
	}
	switch {
	case n == 0:
		return false, nil
	case n == len(items):
		return true, nil
	default:
		return false, ErrServiciosAparte
	}
}

// armarItemsDeServicio valida cada renglón contra el catálogo del ERP a este momento y devuelve el destino de los servicios.
func armarItemsDeServicio(pedidos []PedidoDeItem, c erp.CatalogoDeServicios) ([]Item, erp.Destino, *sobre.Error) {
	noDisponible := func(clave string) *sobre.Error {
		return errConcepto("ConceptoNoDisponible", "Este servicio no se puede pagar en línea en este momento.", clave, nil)
	}
	if c.Destino == nil {
		return nil, erp.Destino{}, noDisponible(pedidos[0].Clave)
	}
	items := make([]Item, 0, len(pedidos))
	for _, p := range pedidos {
		tipo, codigo, vehiculo, ok := erp.LeerClaveDeServicio(p.Clave)
		if !ok {
			return nil, erp.Destino{}, ErrPedidoInvalido
		}
		if p.Modalidad != "Due" || p.Eleccion != nil {
			return nil, erp.Destino{}, errConcepto("ModalidadNoAdmitida", "Este servicio se paga por su valor.", p.Clave, nil)
		}
		if tipo == erp.TipoFacturacion && strings.Contains(codigo, erp.SeparadorDeCombo) {
			item, e := armarCombo(p, codigo, vehiculo, c.Vehiculos)
			if e != nil {
				return nil, erp.Destino{}, e
			}
			items = append(items, item)
			continue
		}
		servicio := buscarServicio(c.Servicios, tipo, codigo)
		if servicio == nil {
			return nil, erp.Destino{}, noDisponible(p.Clave)
		}
		descripcion := servicio.Nombre
		if vehiculo != "" {
			v := buscarVehiculo(c.Vehiculos, vehiculo)
			if v == nil {
				return nil, erp.Destino{}, errConcepto("VehiculoNoDisponible", "Ese vehículo no figura a tu nombre en la cooperativa.", p.Clave, nil)
			}
			precio := v.PreciosPorServicio[codigo]
			if tipo == erp.TipoFacturacion && precio <= 0 {
				// El valor de un servicio facturable lo pone la cooperativa, nunca el asociado.
				return nil, erp.Destino{}, errConcepto("SinPrecio", "Este servicio no tiene un precio para ese vehículo. Consulta con tu cooperativa.", p.Clave, nil)
			}
			if precio > 0 {
				if esperado := int64(math.Round(precio)); p.Valor != esperado {
					return nil, erp.Destino{}, errConcepto("ValorInvalido", "El valor no coincide con el precio del servicio. Actualiza la información.", p.Clave,
						map[string]any{"expected": esperado})
				}
			}
			descripcion = fmt.Sprintf("%s · %s", servicio.Nombre, v.Placa)
		} else if tipo == erp.TipoFacturacion {
			return nil, erp.Destino{}, ErrPedidoInvalido
		}
		if servicio.ValorMaximo != nil && *servicio.ValorMaximo > 0 && float64(p.Valor) > *servicio.ValorMaximo {
			return nil, erp.Destino{}, errConcepto("ValorInvalido", "El valor supera el máximo de este servicio.", p.Clave,
				map[string]any{"maximum": int64(math.Floor(*servicio.ValorMaximo))})
		}
		items = append(items, Item{Clave: p.Clave, Tipo: TipoServicioDelVehiculo, Modalidad: p.Modalidad, Valor: p.Valor, Descripcion: descripcion})
	}
	return items, *c.Destino, nil
}

// armarCombo valida el renglón de un combo: el ERP lo ofrece hoy para ese vehículo y por ese precio.
func armarCombo(p PedidoDeItem, codigo, vehiculo string, vehiculos []erp.VehiculoDelCatalogo) (Item, *sobre.Error) {
	v := buscarVehiculo(vehiculos, vehiculo)
	if v == nil {
		return Item{}, errConcepto("VehiculoNoDisponible", "Ese vehículo no figura a tu nombre en la cooperativa.", p.Clave, nil)
	}
	for _, combo := range v.Combos {
		if !strings.EqualFold(combo.Codigo, codigo) {
			continue
		}
		esperado := int64(math.Round(combo.Precio))
		if esperado <= 0 || p.Valor != esperado {
			return Item{}, errConcepto("ValorInvalido", "El valor no coincide con el precio del combo. Actualiza la información.", p.Clave,
				map[string]any{"expected": esperado})
		}
		return Item{Clave: p.Clave, Tipo: TipoServicioDelVehiculo, Modalidad: p.Modalidad, Valor: p.Valor,
			Descripcion: fmt.Sprintf("%s · %s", combo.Nombre, v.Placa)}, nil
	}
	return Item{}, errConcepto("ComboNoDisponible", "Este combo ya no está disponible. Actualiza la información.", p.Clave, nil)
}

func buscarServicio(l []erp.ServicioDelCatalogo, tipo, codigo string) *erp.ServicioDelCatalogo {
	for i := range l {
		if l[i].Tipo == tipo && strings.EqualFold(l[i].Codigo, codigo) {
			return &l[i]
		}
	}
	return nil
}

// buscarVehiculo: la clave lleva la placa, el lateral o el número interno, como en la caja.
func buscarVehiculo(l []erp.VehiculoDelCatalogo, ref string) *erp.VehiculoDelCatalogo {
	for i := range l {
		v := &l[i]
		if strings.EqualFold(v.Placa, ref) || v.NumeroInterno == ref || (v.Lateral != nil && *v.Lateral == ref) {
			return v
		}
	}
	return nil
}

// esPagoDeServicios dice si los renglones guardados del intento son de servicios del vehículo.
func esPagoDeServicios(items []Item) bool {
	return len(items) > 0 && erp.EsClaveDeServicio(items[0].Clave)
}

// AvisoDeServiciosDelIntento arma el aviso de servicios con lo guardado en el intento.
func AvisoDeServiciosDelIntento(a gen.PaymentAttempt) (erp.AvisoDePagoDeServicios, error) {
	aviso, err := AvisoDelIntento(a)
	if err != nil {
		return erp.AvisoDePagoDeServicios{}, err
	}
	s := erp.AvisoDePagoDeServicios{Referencia: aviso.Referencia, Total: aviso.Total, Aprobado: aviso.Aprobado, Autorizacion: aviso.Pasarela.Autorizacion}
	for _, i := range aviso.Items {
		s.Items = append(s.Items, erp.RenglonDeServicio{Clave: i.Clave, Valor: i.Valor})
	}
	return s, nil
}

// avisarServicios avisa al ERP un intento aprobado de servicios. El ERP sólo lo registra (lo procesa después por su cola),
// así que el resultado en el canal es «aplicado» sin recibo: el comprobante lo da la factura o el recibo del ERP.
func (s *Servicio) avisarServicios(ctx context.Context, a gen.PaymentAttempt, cooperativa uuid.UUID) error {
	avisador, ok := s.o.Avisador.(AvisadorDeServicios)
	if !ok {
		return river.JobCancel(errors.New("pagos: el avisador del ERP no avisa pagos de servicios"))
	}
	aviso, err := AvisoDeServiciosDelIntento(a)
	if err != nil {
		return river.JobCancel(err)
	}
	acuses, err := avisador.AvisarPagoDeServicios(ctx, cooperativa, a.PersonPublicID, aviso)
	if err != nil {
		_ = s.q.SetAttemptErpOutcome(ctx, gen.SetAttemptErpOutcomeParams{ID: a.ID, ErpOutcome: AvisoReintentando})
		var e *erp.ErrorDelERP
		if errors.As(err, &e) && (e.Estado == http.StatusConflict || e.Estado == http.StatusBadRequest || e.Estado == http.StatusUnprocessableEntity) {
			s.alertarAviso(ctx, a, e.Codigo, e.Mensaje)
			return river.JobCancel(err)
		}
		return err
	}
	if err := s.q.SetAttemptErpOutcome(ctx, gen.SetAttemptErpOutcomeParams{ID: a.ID, ErpOutcome: AvisoAplicado}); err != nil {
		return err
	}
	registros := make([]string, 0, len(acuses))
	for _, r := range acuses {
		registros = append(registros, r.Transaccion)
	}
	s.auditar(ctx, "Canal.Pago.AvisoDeServicios", a.ID.String(), map[string]any{"reference": a.Reference, "records": registros})
	s.encolarAvisoAplicado(ctx, a, AvisoAplicado)
	return nil
}

// itemsDelIntento lee los renglones guardados del intento.
func itemsDelIntento(a gen.PaymentAttempt) ([]Item, error) {
	var items []Item
	if err := json.Unmarshal(a.Items, &items); err != nil {
		return nil, fmt.Errorf("pagos: leer los conceptos del intento: %w", err)
	}
	return items, nil
}
