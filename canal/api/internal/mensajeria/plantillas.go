package mensajeria

import "fmt"

// Proposito de un código de un solo uso; decide el texto.
type Proposito string

const (
	ParaActivar          Proposito = "activation"
	ParaDispositivoNuevo Proposito = "new_device"
	ParaRecuperar        Proposito = "recovery"
	ParaCambiarContacto  Proposito = "contact_change"
	ParaPagar            Proposito = "payment"
	ParaRegistrar        Proposito = "register"
	ParaLigarDocumento   Proposito = "link_document"
	ParaUnir             Proposito = "merge"
)

// MensajeDeCodigo arma el mensaje del código. cooperativa es el nombre que la persona reconoce; el texto no nombra
// otra marca que la de la entidad y Cuenta365, y no lleva enlaces (un código nunca se pide por enlace).
func MensajeDeCodigo(canal Canal, destino, cooperativa string, p Proposito, codigo string, minutos int) Mensaje {
	accion := map[Proposito]string{
		ParaActivar:          "activar tu cuenta",
		ParaDispositivoNuevo: "ingresar desde un dispositivo nuevo",
		ParaRecuperar:        "recuperar tu clave",
		ParaCambiarContacto:  "confirmar tu nuevo dato de contacto",
		ParaPagar:            "confirmar un pago en línea",
		ParaRegistrar:        "crear tu cuenta",
		ParaLigarDocumento:   "ligar tu documento a tu cuenta",
		ParaUnir:             "unir tus dos cuentas",
	}[p]
	if canal == SMS {
		return Mensaje{Canal: SMS, Destino: destino,
			Texto: fmt.Sprintf("%s: tu código para %s es %s. Vence en %d min. No lo compartas.", cooperativa, accion, codigo, minutos)}
	}
	return Mensaje{
		Canal:   Correo,
		Destino: destino,
		Asunto:  fmt.Sprintf("Tu código para %s", accion),
		Texto: fmt.Sprintf("Hola:\n\nTu código para %s en Cuenta365 (%s) es:\n\n    %s\n\n"+
			"Vence en %d minutos. Nadie de tu entidad ni de Cuenta365 te lo va a pedir: no lo compartas.\n"+
			"Si no fuiste tú, ignora este mensaje; tu cuenta sigue igual.\n", accion, cooperativa, codigo, minutos),
	}
}

// AvisoDeBloqueo: la cuenta se bloqueó por intentos fallidos (FR-022).
func AvisoDeBloqueo(destino string, minutos int) Mensaje {
	return Mensaje{Canal: Correo, Destino: destino, Asunto: "Bloqueamos el ingreso a tu cuenta por unos minutos",
		Texto: fmt.Sprintf("Hola:\n\nHubo varios intentos fallidos de ingresar a tu cuenta de Cuenta365, así que "+
			"bloqueamos el ingreso por %d minutos.\n\nSi fuiste tú, espera y vuelve a intentarlo, o recupera tu clave. "+
			"Si no fuiste tú, cambia tu clave apenas puedas ingresar.\n", minutos)}
}

// AvisoDeClaveCambiada: se cambió o recuperó la clave.
func AvisoDeClaveCambiada(destino string) Mensaje {
	return Mensaje{Canal: Correo, Destino: destino, Asunto: "Cambiaste la clave de tu cuenta",
		Texto: "Hola:\n\nLa clave de tu cuenta de Cuenta365 acaba de cambiar y cerramos tus otras sesiones.\n\n" +
			"Si no fuiste tú, recupera tu clave enseguida y comunícate con tu entidad.\n"}
}

// AvisoDeContactoCambiado: se avisa al dato anterior (FR-024).
func AvisoDeContactoCambiado(canal Canal, destino, dato string) Mensaje {
	texto := fmt.Sprintf("Hola:\n\nEl %s de tu cuenta de Cuenta365 acaba de cambiar. Desde ahora los avisos y "+
		"códigos llegan al nuevo.\n\nSi no fuiste tú, recupera tu clave enseguida y comunícate con tu entidad.\n", dato)
	if canal == SMS {
		texto = fmt.Sprintf("El %s de tu cuenta de Cuenta365 cambió. Si no fuiste tú, comunícate con tu entidad.", dato)
	}
	return Mensaje{Canal: canal, Destino: destino, Asunto: "Cambiaste un dato de contacto", Texto: texto}
}

// AvisoDeCuentaExistente: alguien pidió crear una cuenta con un correo que ya tiene una (feature 039, FR-006). En pantalla no se dice; el
// dueño del correo sí lo sabe.
func AvisoDeCuentaExistente(destino string) Mensaje {
	return Mensaje{Canal: Correo, Destino: destino, Asunto: "Ya tienes una cuenta en Cuenta365",
		Texto: "Hola:\n\nAlguien pidió crear una cuenta en Cuenta365 con este correo, y ya tienes una. Ingresa con tu correo y tu clave; si no " +
			"la recuerdas, usa «Olvidé mi clave».\n\nSi no fuiste tú, ignora este mensaje; tu cuenta sigue igual.\n"}
}

// AvisoDeCorreoSinCuenta: alguien pidió recuperar la clave con un correo con el que no ingresa ninguna cuenta. Tampoco se dice en pantalla.
func AvisoDeCorreoSinCuenta(destino string) Mensaje {
	return Mensaje{Canal: Correo, Destino: destino, Asunto: "No hay una cuenta con este correo",
		Texto: "Hola:\n\nAlguien pidió recuperar la clave de Cuenta365 con este correo, pero ninguna cuenta ingresa con él. Si fuiste tú, prueba con tu " +
			"documento o con otro correo, o crea tu cuenta gratis.\n\nSi no fuiste tú, ignora este mensaje.\n"}
}

// AvisoDeEliminacion: la persona pidió eliminar su cuenta y hasta cuándo puede recuperarla (FR-011).
func AvisoDeEliminacion(destino, hasta string) Mensaje {
	return Mensaje{Canal: Correo, Destino: destino, Asunto: "Vamos a eliminar tu cuenta",
		Texto: fmt.Sprintf("Hola:\n\nPediste eliminar tu cuenta de Cuenta365. Cerramos tus sesiones y el %s borramos tus datos: no se pueden recuperar "+
			"después.\n\nSi cambias de opinión, ingresa antes de esa fecha y toca «Recuperar mi cuenta». Si no fuiste tú, ingresa, recupérala y "+
			"cambia tu clave enseguida.\n", hasta)}
}

// AvisoDeCuentaRecuperada: se arrepintió dentro del plazo.
func AvisoDeCuentaRecuperada(destino string) Mensaje {
	return Mensaje{Canal: Correo, Destino: destino, Asunto: "Tu cuenta sigue activa",
		Texto: "Hola:\n\nRecuperaste tu cuenta de Cuenta365 y no vamos a eliminar nada.\n\nSi no fuiste tú, cambia tu clave enseguida.\n"}
}

// AvisoDeUnion: dos cuentas de la misma persona quedaron en una (FR-008).
func AvisoDeUnion(destino string) Mensaje {
	return Mensaje{Canal: Correo, Destino: destino, Asunto: "Uniste tus dos cuentas",
		Texto: "Hola:\n\nTus dos cuentas de Cuenta365 quedaron en una sola, con lo que tenías anotado en las dos.\n\n" +
			"Si no fuiste tú, cambia tu clave enseguida.\n"}
}

// AvisoDeDocumentoLigado: la cuenta quedó con el documento de la persona (FR-007).
func AvisoDeDocumentoLigado(destino, entidad string) Mensaje {
	return Mensaje{Canal: Correo, Destino: destino, Asunto: "Ligaste tu documento a tu cuenta",
		Texto: fmt.Sprintf("Hola:\n\nTu cuenta de Cuenta365 quedó con tu documento y ya ves en ella lo de %s.\n\n"+
			"Si no fuiste tú, cambia tu clave enseguida.\n", entidad)}
}
