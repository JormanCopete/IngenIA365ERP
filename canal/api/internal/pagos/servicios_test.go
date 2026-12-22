package pagos

import (
	"testing"

	"github.com/google/uuid"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/erp"
)

func catalogoDePrueba() erp.CatalogoDeServicios {
	lateral := "245"
	maximo := 500000.0
	return erp.CatalogoDeServicios{
		Vehiculos: []erp.VehiculoDelCatalogo{{Placa: "ABC123", NumeroInterno: "15", Lateral: &lateral, PreciosPorServicio: map[string]float64{"RADIO": 85000, "APP": 10000},
			Combos: []erp.ComboDelCatalogo{{Codigo: "APP+RADIO", Nombre: "Combo Radio + App", Codigos: []string{"APP", "RADIO"}, PrecioNormal: 95000, Precio: 90000}}}},
		Servicios: []erp.ServicioDelCatalogo{
			{Codigo: "RADIO", Tipo: erp.TipoFacturacion, Nombre: "Radio"},
			{Codigo: "APP", Tipo: erp.TipoFacturacion, Nombre: "App"},
			{Codigo: "RASTREO", Tipo: erp.TipoFacturacion, Nombre: "Rastreo"},
			{Codigo: "SOAT", Tipo: erp.TipoRecaudo, Nombre: "SOAT", ValorMaximo: &maximo},
		},
		Destino: &erp.Destino{ID: uuid.New(), Sitio: uuid.New(), Nombre: "Pasarela"},
	}
}

func TestLaClaveDeServicioVaYVuelve(t *testing.T) {
	clave := erp.ClaveDeServicio(erp.TipoFacturacion, "radio", "ABC123")
	if clave != "SERVICE:F:RADIO:ABC123" {
		t.Fatalf("clave %s", clave)
	}
	tipo, codigo, vehiculo, ok := erp.LeerClaveDeServicio(clave)
	if !ok || tipo != erp.TipoFacturacion || codigo != "RADIO" || vehiculo != "ABC123" {
		t.Fatalf("leída %s %s %s %v", tipo, codigo, vehiculo, ok)
	}
	if _, _, _, ok := erp.LeerClaveDeServicio("SERVICE:R:SOAT:"); !ok {
		t.Fatal("el recaudo admite el vehículo vacío")
	}
	for _, mala := range []string{"LOAN:1", "SERVICE:F:RADIO:", "SERVICE:X:RADIO:A", "SERVICE:R::A"} {
		if _, _, _, ok := erp.LeerClaveDeServicio(mala); ok {
			t.Fatalf("%s no debería leerse", mala)
		}
	}
}

func TestLosServiciosNoSeMezclan(t *testing.T) {
	if s, e := sonServicios([]PedidoDeItem{{Clave: "SERVICE:F:RADIO:ABC123"}}); !s || e != nil {
		t.Fatal("un pedido sólo de servicios es de servicios")
	}
	if s, e := sonServicios([]PedidoDeItem{{Clave: "LOAN:1"}}); s || e != nil {
		t.Fatal("un pedido sin servicios no es de servicios")
	}
	if _, e := sonServicios([]PedidoDeItem{{Clave: "LOAN:1"}, {Clave: "SERVICE:F:RADIO:ABC123"}}); e != ErrServiciosAparte {
		t.Fatal("mezclar servicios con otros conceptos se rechaza")
	}
}

func TestArmarItemsDeServicio(t *testing.T) {
	c := catalogoDePrueba()
	items, destino, e := armarItemsDeServicio([]PedidoDeItem{
		{Clave: "SERVICE:F:RADIO:245", Modalidad: "Due", Valor: 85000},
		{Clave: "SERVICE:R:SOAT:", Modalidad: "Due", Valor: 350000},
	}, c)
	if e != nil {
		t.Fatalf("error %v", e)
	}
	if destino.ID != c.Destino.ID || len(items) != 2 || items[0].Descripcion != "Radio · ABC123" || items[0].Tipo != TipoServicioDelVehiculo {
		t.Fatalf("items %+v destino %v", items, destino)
	}

	casos := []struct {
		nombre string
		item   PedidoDeItem
		codigo string
	}{
		{"precio distinto", PedidoDeItem{Clave: "SERVICE:F:RADIO:ABC123", Modalidad: "Due", Valor: 80000}, "Canal.Pago.ValorInvalido"},
		{"facturable sin precio", PedidoDeItem{Clave: "SERVICE:F:RASTREO:ABC123", Modalidad: "Due", Valor: 10000}, "Canal.Pago.SinPrecio"},
		{"sobre el máximo", PedidoDeItem{Clave: "SERVICE:R:SOAT:", Modalidad: "Due", Valor: 600000}, "Canal.Pago.ValorInvalido"},
		{"vehículo ajeno", PedidoDeItem{Clave: "SERVICE:F:APP:XYZ987", Modalidad: "Due", Valor: 10000}, "Canal.Pago.VehiculoNoDisponible"},
		{"servicio no ofrecido", PedidoDeItem{Clave: "SERVICE:F:GPS:ABC123", Modalidad: "Due", Valor: 10000}, "Canal.Pago.ConceptoNoDisponible"},
		{"tipo cruzado", PedidoDeItem{Clave: "SERVICE:R:RADIO:ABC123", Modalidad: "Due", Valor: 85000}, "Canal.Pago.ConceptoNoDisponible"},
		{"modalidad parcial", PedidoDeItem{Clave: "SERVICE:F:APP:ABC123", Modalidad: "Partial", Valor: 10000}, "Canal.Pago.ModalidadNoAdmitida"},
	}
	for _, caso := range casos {
		if _, _, e := armarItemsDeServicio([]PedidoDeItem{caso.item}, c); e == nil || e.Codigo != caso.codigo {
			t.Errorf("%s: esperaba %s y salió %v", caso.nombre, caso.codigo, e)
		}
	}

	c.Destino = nil
	if _, _, e := armarItemsDeServicio([]PedidoDeItem{{Clave: "SERVICE:F:APP:ABC123", Modalidad: "Due", Valor: 1}}, c); e == nil ||
		e.Codigo != "Canal.Pago.ConceptoNoDisponible" {
		t.Fatal("sin destino publicado no se paga")
	}
}

func TestElComboVaEnUnSoloRenglonPorSuPrecio(t *testing.T) {
	c := catalogoDePrueba()
	items, _, e := armarItemsDeServicio([]PedidoDeItem{{Clave: "SERVICE:F:APP+RADIO:ABC123", Modalidad: "Due", Valor: 90000}}, c)
	if e != nil {
		t.Fatalf("error %v", e)
	}
	if len(items) != 1 || items[0].Valor != 90000 || items[0].Descripcion != "Combo Radio + App · ABC123" {
		t.Fatalf("items %+v", items)
	}

	for _, caso := range []struct {
		nombre, clave string
		valor         int64
		codigo        string
	}{
		{"precio distinto", "SERVICE:F:APP+RADIO:ABC123", 95000, "Canal.Pago.ValorInvalido"},
		{"combo que no existe", "SERVICE:F:APP+RASTREO:ABC123", 90000, "Canal.Pago.ComboNoDisponible"},
		{"vehículo ajeno", "SERVICE:F:APP+RADIO:XYZ987", 90000, "Canal.Pago.VehiculoNoDisponible"},
	} {
		if _, _, e := armarItemsDeServicio([]PedidoDeItem{{Clave: caso.clave, Modalidad: "Due", Valor: caso.valor}}, c); e == nil || e.Codigo != caso.codigo {
			t.Errorf("%s: esperaba %s y salió %v", caso.nombre, caso.codigo, e)
		}
	}
}
