package identidad

import (
	"net/http"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/opciones"
)

// Registrar pone las rutas de identidad de /api/v1 (contracts/canal-api.md §A, «Identidad»).
func (s *Servicio) Registrar(m Registrador) {
	publica := func(patron string, h http.HandlerFunc) { m.Manejar(patron, h) }
	conSesion := func(patron string, h http.HandlerFunc) { m.Manejar(patron, s.ConSesion(h)) }
	con := func(x exigencia, patron string, h http.HandlerFunc) { m.Manejar(patron, s.exigir(x, h)) }

	// Activación (FR-016 a FR-020).
	publica("POST /api/v1/activation/start", s.iniciarActivacion)
	publica("POST /api/v1/activation/send", s.enviarCodigo(propositoActivacion))
	publica("POST /api/v1/activation/verify", s.verificarActivacion)
	publica("POST /api/v1/activation/complete", s.completarActivacion)

	// Ingreso (FR-021, FR-022) y recuperación (FR-023).
	publica("POST /api/v1/auth/login", s.ingresar)
	publica("POST /api/v1/auth/login/send", s.enviarCodigo(propositoDispositivo))
	publica("POST /api/v1/auth/login/verify", s.verificarIngreso)
	publica("POST /api/v1/auth/passkey/options", s.opcionesDeIngreso)
	publica("POST /api/v1/auth/passkey/verify", s.verificarIngresoConPasskey)
	publica("POST /api/v1/auth/recovery/start", s.iniciarRecuperacion)
	publica("POST /api/v1/auth/recovery/send", s.enviarCodigo(propositoRecuperacion))
	publica("POST /api/v1/auth/recovery/verify", s.verificarRecuperacion)
	publica("POST /api/v1/auth/recovery/complete", s.completarRecuperacion)
	publica("POST /api/v1/auth/logout", s.salir)

	// Registro gratuito y textos de la plataforma (feature 039; contracts/cuenta-y-finanzas.md §B).
	publica("GET /api/v1/platform/legal", s.textosDeLaPlataforma)
	publica("POST /api/v1/register/start", s.iniciarRegistro)
	publica("POST /api/v1/register/send", s.enviarCodigo(propositoRegistro))
	publica("POST /api/v1/register/verify", s.verificarRegistro)
	publica("POST /api/v1/register/complete", s.completarRegistro)

	// Sesión (FR-025, FR-027). GET /session no cuenta como actividad.
	con(exigencia{sinAnotar: true, personal: true, enEliminacion: true}, "GET /api/v1/session", s.estadoDeLaSesion)
	con(exigencia{enEliminacion: true}, "POST /api/v1/session/keepalive", s.seguir)
	conSesion("POST /api/v1/session/tenant", s.elegirCooperativa)
	conSesion("PUT /api/v1/session/personal", s.mantenerPersonal)
	con(exigencia{personal: true}, "POST /api/v1/session/unlock", s.desbloquear)

	// La cuenta personal (feature 039): textos de la plataforma, ligar el documento, unir y eliminar.
	con(exigencia{personal: true}, "GET /api/v1/me/legal", s.misTextos)
	con(exigencia{personal: true}, "POST /api/v1/me/legal", s.aceptarTextos)
	conSesion("POST /api/v1/me/document/start", s.iniciarLigar)
	conSesion("POST /api/v1/me/document/send", s.enviarCodigo(propositoLigar))
	conSesion("POST /api/v1/me/document/verify", s.verificarLigar)
	conSesion("POST /api/v1/me/document/complete", s.completarLigar)
	conSesion("POST /api/v1/me/merge/start", s.iniciarUnion)
	conSesion("POST /api/v1/me/merge/send", s.enviarCodigo(propositoUnir))
	conSesion("POST /api/v1/me/merge/verify", s.verificarUnion)
	conSesion("POST /api/v1/me/deletion", s.eliminarCuenta)
	con(exigencia{enEliminacion: true}, "POST /api/v1/me/deletion/cancel", s.recuperarCuenta)

	// Perfil (FR-024, FR-027).
	con(exigencia{personal: true, enEliminacion: true}, "GET /api/v1/me", s.perfil)
	conSesion("POST /api/v1/me/contact", s.pedirCambioDeContacto)
	conSesion("POST /api/v1/me/contact/send", s.enviarCodigo(propositoContacto))
	conSesion("POST /api/v1/me/contact/verify", s.confirmarCambioDeContacto)
	conSesion("POST /api/v1/me/password", s.cambiarClave)
	conSesion("GET /api/v1/me/devices", s.dispositivos)
	conSesion("DELETE /api/v1/me/devices/{id}", s.revocarDispositivo)
	conSesion("DELETE /api/v1/me/sessions/{id}", s.cerrarSesion)
	conSesion("POST /api/v1/me/passkeys/options", s.opcionesDeRegistro)
	conSesion("POST /api/v1/me/passkeys", s.registrarPasskey)

	// Código para confirmar un pago, si la cooperativa lo exige (FR-009).
	paraPagar := func(patron string, h http.HandlerFunc) {
		m.Manejar(patron, s.Acotada(opciones.Con(h, opciones.Pagar, opciones.ServiciosDelVehiculo)))
	}
	paraPagar("POST /api/v1/payments/otp", s.iniciarCodigoDePago)
	paraPagar("POST /api/v1/payments/otp/send", s.enviarCodigo(propositoPago))
	paraPagar("POST /api/v1/payments/otp/verify", s.verificarCodigoDePago)
}
