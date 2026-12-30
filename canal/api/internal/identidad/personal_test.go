package identidad

import (
	"context"
	"encoding/json"
	"fmt"
	"net/http"
	"strings"
	"testing"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5/pgxpool"

	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/dbtest"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/db/gen"
	"github.com/jormancopete/ingenia365erp/canal/api/internal/erp"
)

// La cuenta personal (feature 039, M2) contra PostgreSQL real, en su propia base: los textos de la plataforma son uno solo para todos.

const claveDePrueba = "Cafetal2026x"

func TestCuentaPersonal(t *testing.T) {
	pool := dbtest.Migrada(t)
	t.Run("cerrado mientras falten los textos o la zona personal", func(t *testing.T) { registroCerrado(t, pool) })
	t.Run("registro gratuito", func(t *testing.T) { registroGratuito(t, pool) })
	t.Run("un correo con cuenta no se delata", func(t *testing.T) { correoConCuenta(t, pool) })
	t.Run("ingreso y recuperación con el correo", func(t *testing.T) { ingresoConCorreo(t, pool) })
	t.Run("un correo de dos personas ingresa con el documento", func(t *testing.T) { correoCompartido(t, pool) })
	t.Run("textos nuevos de la plataforma", func(t *testing.T) { textosNuevos(t, pool) })
	t.Run("la zona personal abierta en un equipo", func(t *testing.T) { zonaPersonalAbierta(t, pool) })
	t.Run("ligar el documento", func(t *testing.T) { ligarDocumento(t, pool) })
	t.Run("unir dos cuentas", func(t *testing.T) { unirCuentas(t, pool) })
	t.Run("uniones que no se hacen", func(t *testing.T) { unionesNegadas(t, pool) })
	t.Run("eliminar, arrepentirse y suprimir", func(t *testing.T) { eliminarCuenta(t, pool) })
}

func (b *banco) publicarTextos(version int) {
	b.t.Helper()
	ctx := context.Background()
	for _, k := range []string{"Terms", "DataPolicy"} {
		if err := b.q.UpsertPlatformLegalText(ctx, gen.UpsertPlatformLegalTextParams{Kind: k, Version: int32(version), Content: "Texto de " + k,
			PublishedAt: time.Now()}); err != nil {
			b.t.Fatal(err)
		}
	}
	if err := b.q.UpsertPlatformOptions(ctx, gen.UpsertPlatformOptionsParams{Zone: "personal",
		Options: json.RawMessage(`[{"code":"finances","kind":"System","name":"Mis finanzas","icon":"piggy","quick":true}]`)}); err != nil {
		b.t.Fatal(err)
	}
}

func versionDeTextos(version int) []map[string]any {
	return []map[string]any{{"kind": "Terms", "version": version}, {"kind": "DataPolicy", "version": version}}
}

// versionVigente de los textos de la plataforma en la base de estas pruebas.
func (b *banco) versionVigente() int {
	b.t.Helper()
	filas, err := b.q.ListPlatformLegalTexts(context.Background())
	if err != nil || len(filas) != 2 {
		b.t.Fatalf("textos: %v %v", filas, err)
	}
	return int(filas[0].Version)
}

// correoNuevo único por prueba: el freno y los límites van por correo.
func correoNuevo(nombre string) string {
	return fmt.Sprintf("%s%d@correo.test", nombre, numeroDePrueba.Add(1))
}

// registrar recorre el registro gratuito completo y deja la sesión en las cookies.
func (b *banco) registrar(correo string) {
	b.t.Helper()
	r := b.pedir("POST", "/api/v1/register/start", map[string]string{"email": correo})
	if r.estado != 200 || r.texto("challengeId") == "" {
		b.t.Fatalf("start: %d %s", r.estado, r.crudo)
	}
	r = b.pedir("POST", "/api/v1/register/verify", map[string]string{"challengeId": r.texto("challengeId"), "code": b.codigoEnviadoA(correo)})
	if r.estado != 200 || r.texto("registrationToken") == "" {
		b.t.Fatalf("verify: %d %s", r.estado, r.crudo)
	}
	r = b.pedir("POST", "/api/v1/register/complete", map[string]any{"registrationToken": r.texto("registrationToken"), "firstNames": "Ana  María",
		"lastNames": "Núñez", "password": claveDePrueba, "adult": true, "acceptances": versionDeTextos(b.versionVigente())})
	if r.estado != 201 {
		b.t.Fatalf("complete: %d %s", r.estado, r.crudo)
	}
}

func (b *banco) yo() map[string]any {
	b.t.Helper()
	r := b.pedir("GET", "/api/v1/me", nil)
	if r.estado != 200 {
		b.t.Fatalf("me: %d %s", r.estado, r.crudo)
	}
	return r.cuerpo
}

func (b *banco) cuentaDelCorreo(correo string) gen.Account {
	b.t.Helper()
	a, err := b.q.GetAccountByLoginEmail(context.Background(), &correo)
	if err != nil {
		b.t.Fatalf("cuenta de %s: %v", correo, err)
	}
	return a
}

func registroCerrado(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, time.Millisecond)
	if r := b.pedir("POST", "/api/v1/register/start", map[string]string{"email": "nadie@correo.test"}); r.codigo() != "Canal.Registro.Cerrado" {
		t.Errorf("sin textos: %d %s", r.estado, r.crudo)
	}
	if r := b.pedir("GET", "/api/v1/platform/legal", nil); r.estado != 200 || len(r.cuerpo["legalTexts"].([]any)) != 0 {
		t.Errorf("textos sin publicar: %d %s", r.estado, r.crudo)
	}
	b.publicarTextos(1)
	if err := b.q.UpsertPlatformOptions(context.Background(), gen.UpsertPlatformOptionsParams{Zone: "personal", Options: json.RawMessage(`[]`)}); err != nil {
		t.Fatal(err)
	}
	if r := b.pedir("POST", "/api/v1/register/start", map[string]string{"email": "nadie@correo.test"}); r.codigo() != "Canal.Registro.Cerrado" {
		t.Errorf("sin nada en la zona personal no hay para qué registrarse: %s", r.crudo)
	}
	if len(b.correo.Enviados()) != 0 {
		t.Error("cerrado no envía nada")
	}
}

func registroGratuito(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, time.Millisecond)
	b.publicarTextos(1)
	correo := correoNuevo("ana")

	if r := b.pedir("POST", "/api/v1/register/start", map[string]string{"email": "sin-arroba"}); r.codigo() != "Canal.Correo.Invalido" {
		t.Errorf("correo mal escrito: %s", r.crudo)
	}
	r := b.pedir("POST", "/api/v1/register/start", map[string]string{"email": " " + strings.ToUpper(correo) + " "})
	if r.estado != 200 || r.texto("sentTo") != "a•••@c•••.test" {
		t.Fatalf("start: %d %s", r.estado, r.crudo)
	}
	if m, _ := b.correo.Ultimo(correo); !strings.Contains(m.Texto, "crear tu cuenta") {
		t.Errorf("el mensaje dice para qué es el código: %q", m.Texto)
	}
	r = b.pedir("POST", "/api/v1/register/verify", map[string]string{"challengeId": r.texto("challengeId"), "code": b.codigoEnviadoA(correo)})
	if r.estado != 200 || len(r.cuerpo["legalTexts"].([]any)) != 2 || r.cuerpo["hasDocumentAccount"] != false {
		t.Fatalf("verify: %d %s", r.estado, r.crudo)
	}
	permiso := r.texto("registrationToken")
	completar := func(cambios map[string]any) respuesta {
		cuerpo := map[string]any{"registrationToken": permiso, "firstNames": "Ana  María\n", "lastNames": "Núñez", "password": claveDePrueba, "adult": true,
			"acceptances": versionDeTextos(1)}
		for k, v := range cambios {
			cuerpo[k] = v
		}
		return b.pedir("POST", "/api/v1/register/complete", cuerpo)
	}
	for _, c := range []struct {
		cambios map[string]any
		codigo  string
	}{
		{map[string]any{"adult": false}, "Canal.Registro.MayorDeEdad"},
		{map[string]any{"firstNames": "  "}, "Canal.Registro.Nombre"},
		{map[string]any{"password": "password1"}, "Canal.Clave.Debil"},
		{map[string]any{"acceptances": []map[string]any{{"kind": "Terms", "version": 1}}}, "Canal.Activacion.TextosDesactualizados"},
		{map[string]any{"registrationToken": "inventado"}, "Canal.Permiso.Vencido"},
	} {
		if r := completar(c.cambios); r.codigo() != c.codigo {
			t.Errorf("%v: %d %s", c.cambios, r.estado, r.crudo)
		}
	}
	if r := completar(nil); r.estado != 201 || b.cookies[CookieDeSesion] == nil || b.cookies[CookieDeDispositivo] == nil {
		t.Fatalf("complete: %d %s", r.estado, r.crudo)
	}
	if r := completar(nil); r.codigo() != "Canal.Permiso.Vencido" {
		t.Errorf("el permiso es de un solo uso: %s", r.crudo)
	}

	yo := b.yo()
	cuenta := yo["account"].(map[string]any)
	if cuenta["firstNames"] != "Ana María" || cuenta["hasDocument"] != false || cuenta["documentNumberMasked"] != nil || cuenta["loginEmailMasked"] != "a•••@c•••.test" {
		t.Errorf("cuenta sin documento: %v", cuenta)
	}
	if len(yo["tenants"].([]any)) != 0 || yo["platformLegalPending"] != false || yo["deletion"] != nil {
		t.Errorf("sin entidades y con los textos aceptados: %v", yo)
	}
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 204 {
		t.Errorf("la zona personal: %d %s", r.estado, r.crudo)
	}
	if r := b.pedir("GET", "/api/v1/prueba/acotada", nil); r.estado == 200 {
		t.Errorf("sin documento no hay nada de ninguna entidad: %s", r.crudo)
	}
}

func correoConCuenta(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, 50*time.Millisecond)
	b.publicarTextos(1)
	correo := correoNuevo("beto")
	b.registrar(correo)
	b.cookies = map[string]*http.Cookie{}

	conCuenta := b.pedir("POST", "/api/v1/register/start", map[string]string{"email": correo})
	nuevo := b.pedir("POST", "/api/v1/register/start", map[string]string{"email": correoNuevo("beto")})
	if conCuenta.estado != 200 || conCuenta.estado != nuevo.estado || len(conCuenta.cuerpo) != len(nuevo.cuerpo) || conCuenta.texto("sentTo") != nuevo.texto("sentTo") {
		t.Fatalf("las respuestas difieren: %s / %s", conCuenta.crudo, nuevo.crudo)
	}
	m, _ := b.correo.Ultimo(correo)
	if !strings.Contains(m.Asunto, "Ya tienes una cuenta") || patronCodigo.MatchString(m.Texto) {
		t.Errorf("el dueño del correo se entera, sin código: %+v", m)
	}
	r := b.pedir("POST", "/api/v1/register/verify", map[string]string{"challengeId": conCuenta.texto("challengeId"), "code": "123456"})
	if r.codigo() != "Canal.Codigo.Incorrecto" {
		t.Errorf("el señuelo responde como cualquier código errado: %s", r.crudo)
	}
	if r := b.pedir("POST", "/api/v1/register/send", map[string]string{"challengeId": conCuenta.texto("challengeId"), "channel": "email"}); r.estado != 202 {
		t.Errorf("reenviar: %d %s", r.estado, r.crudo)
	}

	// Dos registros del mismo correo: el que termina de segundo no crea otra cuenta.
	otro := correoNuevo("carlos")
	permisos := []string{}
	for range 2 {
		r := b.pedir("POST", "/api/v1/register/start", map[string]string{"email": otro})
		r = b.pedir("POST", "/api/v1/register/verify", map[string]string{"challengeId": r.texto("challengeId"), "code": b.codigoEnviadoA(otro)})
		permisos = append(permisos, r.texto("registrationToken"))
	}
	esperado := []int{201, 409}
	for i, p := range permisos {
		if r := b.pedir("POST", "/api/v1/register/complete", map[string]any{"registrationToken": p, "firstNames": "Carlos", "password": claveDePrueba,
			"adult": true, "acceptances": versionDeTextos(1)}); r.estado != esperado[i] {
			t.Errorf("registro %d: %d %s", i+1, r.estado, r.crudo)
		}
	}
}

func ingresoConCorreo(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, 50*time.Millisecond)
	b.publicarTextos(1)
	correo := correoNuevo("diana")
	b.registrar(correo)
	delete(b.cookies, CookieDeSesion)

	if r := b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": strings.ToUpper(correo), "password": claveDePrueba}); r.cuerpo["session"] == nil {
		t.Fatalf("con el equipo de confianza entra de una vez: %d %s", r.estado, r.crudo)
	}
	b.cookies = map[string]*http.Cookie{}
	r := b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": correo, "password": claveDePrueba})
	if r.texto("challengeId") == "" || b.cookies[CookieDeSesion] != nil {
		t.Errorf("en otro equipo pide código: %s", r.crudo)
	}

	// Recuperar: el mismo formato y la misma máscara haya o no cuenta.
	conCuenta := b.pedir("POST", "/api/v1/auth/recovery/start", map[string]string{"email": correo})
	ajeno := correoNuevo("diana")
	sinCuenta := b.pedir("POST", "/api/v1/auth/recovery/start", map[string]string{"email": ajeno})
	if conCuenta.estado != 200 || fmt.Sprint(conCuenta.cuerpo["channels"]) != fmt.Sprint(sinCuenta.cuerpo["channels"]) {
		t.Fatalf("la recuperación delata: %s / %s", conCuenta.crudo, sinCuenta.crudo)
	}
	enviar := func(id, canal string) respuesta {
		return b.pedir("POST", "/api/v1/auth/recovery/send", map[string]string{"challengeId": id, "channel": canal})
	}
	e1, e2 := enviar(conCuenta.texto("challengeId"), "email"), enviar(sinCuenta.texto("challengeId"), "email")
	if e1.estado != 202 || e1.estado != e2.estado || e1.texto("sentTo") != e2.texto("sentTo") {
		t.Errorf("el envío delata: %s / %s", e1.crudo, e2.crudo)
	}
	if s1, s2 := enviar(conCuenta.texto("challengeId"), "sms"), enviar(sinCuenta.texto("challengeId"), "sms"); s1.codigo() != s2.codigo() {
		t.Errorf("pedir el código por SMS delata: %s / %s", s1.crudo, s2.crudo)
	}
	// A los dos se les escribe: si a uno no, el tiempo o una falla del correo dirían cuál tiene cuenta.
	if m, llego := b.correo.Ultimo(ajeno); !llego || !strings.Contains(m.Asunto, "No hay una cuenta") {
		t.Errorf("al correo sin cuenta le llega el aviso, sin código: %+v", m)
	}
	r = b.pedir("POST", "/api/v1/auth/recovery/verify", map[string]string{"challengeId": conCuenta.texto("challengeId"), "code": b.codigoEnviadoA(correo)})
	if r = b.pedir("POST", "/api/v1/auth/recovery/complete", map[string]string{"recoveryToken": r.texto("recoveryToken"), "password": "OtraClave2027"}); r.estado != 204 {
		t.Fatalf("recuperar: %d %s", r.estado, r.crudo)
	}

	// El freno va por correo, exista o no la cuenta.
	for _, c := range []string{correo, ajeno} {
		for range FallosParaBloquear {
			if r := b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": c, "password": "Errada2026x"}); r.codigo() != "Canal.Ingreso.Invalido" {
				t.Fatalf("fallo de %s: %s", c, r.crudo)
			}
		}
		if r := b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": c, "password": "OtraClave2027"}); r.codigo() != "Canal.Ingreso.Bloqueado" {
			t.Errorf("tras los fallos se bloquea: %s", r.crudo)
		}
	}
}

// Una pareja con un solo correo: la segunda entra con su documento, y ese correo no es la llave de las dos.
func correoCompartido(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, time.Millisecond)
	b.publicarTextos(1)
	coop, correo := b.cooperativa("Entidad Pareja"), correoNuevo("pareja")
	docs := []Documento{documentoNuevo(), documentoNuevo()}
	for _, d := range docs {
		persona := uuid.New()
		b.habilitar(coop, d, persona, time.Now().Add(-time.Hour), "enabled")
		b.erp.poner(persona, correo, "")
		b.cookies = map[string]*http.Cookie{}
		b.activar(d, correo, claveDePrueba)
	}
	yo := b.yo()["account"].(map[string]any)
	if yo["loginEmailMasked"] != nil || yo["emailMasked"] == nil {
		t.Errorf("la segunda conserva el contacto pero no entra con él: %v", yo)
	}
	confirmar := func() respuesta {
		t.Helper()
		r := b.pedir("POST", "/api/v1/me/contact", map[string]string{"field": "email", "value": correo})
		if r.estado != 200 {
			t.Fatalf("confirmar el mismo correo: %d %s", r.estado, r.crudo)
		}
		return b.pedir("POST", "/api/v1/me/contact/verify", map[string]string{"challengeId": r.texto("challengeId"), "code": b.codigoEnviadoA(correo)})
	}
	if r := confirmar(); r.codigo() != "Canal.Correo.EnUso" {
		t.Errorf("confirmarlo no se lo quita a la primera: %d %s", r.estado, r.crudo)
	}
	if yo := b.yo(); yo["platformLegalPending"] != true {
		t.Errorf("activar en una entidad no acepta los textos de la plataforma: %v", yo["platformLegalPending"])
	}
	if a := b.cuentaDelCorreo(correo); a.DocumentNumber == nil || *a.DocumentNumber != docs[0].Numero {
		t.Errorf("el correo es de la primera: %v", a.DocumentNumber)
	}
	// Quien activó antes de esta entrega no tenía correo para ingresar: confirma el que ya usa, sin que su entidad reciba una novedad.
	if _, err := pool.Exec(context.Background(), "UPDATE accounts SET login_email = NULL WHERE login_email = $1", correo); err != nil {
		t.Fatal(err)
	}
	novedades := len(b.cola.jobs)
	if r := confirmar(); r.estado != 200 || b.yo()["account"].(map[string]any)["loginEmailMasked"] == nil {
		t.Errorf("confirmar el correo propio: %d %s", r.estado, r.crudo)
	}
	if len(b.cola.jobs) != novedades {
		t.Errorf("el dato no cambió: %d novedades de más", len(b.cola.jobs)-novedades)
	}
	if r := b.pedir("POST", "/api/v1/me/contact", map[string]string{"field": "email", "value": correo}); r.codigo() != "Canal.Contacto.Igual" {
		t.Errorf("ya confirmado: %s", r.crudo)
	}
	delete(b.cookies, CookieDeSesion)
	if r := b.pedir("POST", "/api/v1/auth/login", map[string]string{"documentType": docs[1].Tipo, "documentNumber": docs[1].Numero, "password": claveDePrueba}); r.cuerpo["session"] == nil {
		t.Errorf("la segunda entra con su documento: %s", r.crudo)
	}
}

func textosNuevos(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, time.Millisecond)
	b.publicarTextos(1)
	b.registrar(correoNuevo("elena"))
	b.publicarTextos(2)
	b.publicarTextos(1) // una réplica atrasada no devuelve la versión

	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.codigo() != "Canal.Textos.PorAceptar" {
		t.Errorf("con textos nuevos hay que aceptarlos: %d %s", r.estado, r.crudo)
	}
	if r := b.pedir("GET", "/api/v1/prueba/propio", nil); r.estado != 204 {
		t.Errorf("llevarse lo suyo no lo exige: %d %s", r.estado, r.crudo)
	}
	r := b.pedir("GET", "/api/v1/me/legal", nil)
	if len(r.cuerpo["pending"].([]any)) != 2 || r.cuerpo["adultDeclared"] != true {
		t.Fatalf("pendientes: %s", r.crudo)
	}
	if r := b.pedir("POST", "/api/v1/me/legal", map[string]any{"acceptances": versionDeTextos(1)}); r.codigo() != "Canal.Activacion.TextosDesactualizados" {
		t.Errorf("aceptar la versión vieja: %s", r.crudo)
	}
	if r := b.pedir("POST", "/api/v1/me/legal", map[string]any{"acceptances": versionDeTextos(2)}); r.estado != 200 || len(r.cuerpo["pending"].([]any)) != 0 {
		t.Errorf("aceptar: %d %s", r.estado, r.crudo)
	}
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 204 {
		t.Errorf("aceptados, sigue: %d %s", r.estado, r.crudo)
	}

	// Quien activó con una entidad no ha dicho que es mayor de edad.
	coop, doc, persona := b.cooperativa("Entidad Mayor"), documentoNuevo(), uuid.New()
	b.habilitar(coop, doc, persona, time.Now().Add(-time.Hour), "enabled")
	correo := correoNuevo("fabio")
	b.erp.poner(persona, correo, "")
	b.cookies = map[string]*http.Cookie{}
	b.activar(doc, correo, claveDePrueba)
	if r := b.pedir("POST", "/api/v1/me/legal", map[string]any{"acceptances": versionDeTextos(2)}); r.codigo() != "Canal.Registro.MayorDeEdad" {
		t.Errorf("falta decir que es mayor de edad: %s", r.crudo)
	}
	if r := b.pedir("GET", "/api/v1/me/legal", nil); len(r.cuerpo["pending"].([]any)) != 2 {
		t.Errorf("sin la declaración no queda aceptado nada: %s", r.crudo)
	}
	b.pedir("POST", "/api/v1/me/legal", map[string]any{"acceptances": versionDeTextos(2), "adult": true})
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 204 {
		t.Errorf("con todo aceptado: %d %s", r.estado, r.crudo)
	}
}

func zonaPersonalAbierta(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, time.Millisecond)
	b.publicarTextos(b.versionVigente())
	coop, doc, persona, correo := b.cooperativa("Entidad Abierta"), documentoNuevo(), uuid.New(), correoNuevo("gloria")
	b.habilitar(coop, doc, persona, time.Now().Add(-time.Hour), "enabled")
	b.erp.poner(persona, correo, "")
	b.activar(doc, correo, claveDePrueba)
	b.pedir("POST", "/api/v1/me/legal", map[string]any{"acceptances": versionDeTextos(b.versionVigente()), "adult": true})
	if r := b.pedir("POST", "/api/v1/session/tenant", map[string]any{"tenantPublicId": coop.TenantPublicID}); r.estado != 200 {
		t.Fatalf("elegir: %s", r.crudo)
	}

	// Sin pedirlo, a los cinco minutos se cierra todo.
	b.reloj.avanzar(6 * time.Minute)
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 401 {
		t.Errorf("sin pedirlo, la sesión termina entera: %d", r.estado)
	}
	ingresar := func() {
		t.Helper()
		if r := b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": correo, "password": claveDePrueba}); r.cuerpo["session"] == nil {
			t.Fatalf("ingreso: %d %s", r.estado, r.crudo)
		}
	}
	ingresar()
	if p := b.yo()["personal"].(map[string]any); p["canKeep"] != true || p["kept"] != false || p["days"] != float64(30) {
		t.Errorf("se puede pedir en este equipo: %v", p)
	}
	r := b.pedir("PUT", "/api/v1/session/personal", map[string]any{"keep": true})
	if r.estado != 200 || r.texto("personalExpiresAt") == "" {
		t.Fatalf("mantener abierta: %d %s", r.estado, r.crudo)
	}
	if vive := b.cookies[CookieDeSesion].Expires.Sub(b.reloj.ahora()); vive < 29*24*time.Hour {
		t.Errorf("la cookie vive lo que la zona personal: %v", vive)
	}
	b.pedir("POST", "/api/v1/session/tenant", map[string]any{"tenantPublicId": coop.TenantPublicID})

	b.reloj.avanzar(3 * 24 * time.Hour)
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 204 {
		t.Fatalf("a los tres días sigue abierta la zona personal: %d %s", r.estado, r.crudo)
	}
	if s := b.pedir("GET", "/api/v1/session", nil); s.texto("level") != NivelPersonal {
		t.Errorf("nivel: %s", s.crudo)
	}
	// Lo de la entidad y lo de seguridad piden la clave, aunque se acabe de usar lo personal.
	for _, ruta := range [][2]string{{"GET", "/api/v1/prueba/acotada"}, {"GET", "/api/v1/me/devices"}, {"POST", "/api/v1/session/keepalive"},
		{"POST", "/api/v1/session/tenant"}, {"PUT", "/api/v1/session/personal"}, {"POST", "/api/v1/me/deletion"}, {"POST", "/api/v1/me/merge/start"},
		{"POST", "/api/v1/me/document/start"}, {"POST", "/api/v1/me/contact"}} {
		if r := b.pedir(ruta[0], ruta[1], map[string]any{}); r.estado != 403 || r.codigo() != ErrPideClave.Codigo {
			t.Errorf("%s con la sesión reducida: %d %s", ruta[1], r.estado, r.crudo)
		}
	}
	if yo := b.yo(); yo["tenant"] != nil || len(yo["tenants"].([]any)) != 1 {
		t.Errorf("ve a qué entidades puede entrar, con ninguna abierta: %v", yo["tenant"])
	}

	vieja := b.cookies[CookieDeSesion]
	if r := b.pedir("POST", "/api/v1/session/unlock", map[string]any{"password": "Errada2026x"}); r.estado != 422 || r.codigo() != "Canal.Clave.Incorrecta" {
		t.Errorf("clave errada: %d %s", r.estado, r.crudo)
	}
	r = b.pedir("POST", "/api/v1/session/unlock", map[string]any{"password": claveDePrueba})
	if r.estado != 200 || r.cuerpo["session"].(map[string]any)["level"] != NivelCompleto {
		t.Fatalf("con la clave vuelve la completa: %d %s", r.estado, r.crudo)
	}
	if r := b.pedir("POST", "/api/v1/session/tenant", map[string]any{"tenantPublicId": coop.TenantPublicID}); r.estado != 200 {
		t.Errorf("y entra a la entidad: %s", r.crudo)
	}
	nueva := b.cookies[CookieDeSesion]
	b.cookies[CookieDeSesion] = vieja
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 401 {
		t.Errorf("el token de antes ya no sirve: %d", r.estado)
	}
	b.cookies[CookieDeSesion] = nueva

	// A los treinta días del último ingreso con clave se cierra; dejar de quererla la cierra con la completa.
	b.reloj.avanzar(30*24*time.Hour + time.Minute)
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 401 {
		t.Errorf("vencida: %d", r.estado)
	}
	ingresar()
	if p := b.yo()["personal"].(map[string]any); p["kept"] != true {
		t.Errorf("el equipo recuerda que la persona lo pidió: %v", p)
	}
	if r := b.pedir("PUT", "/api/v1/session/personal", map[string]any{"keep": false}); r.estado != 200 {
		t.Errorf("dejar de mantenerla: %s", r.crudo)
	}
	b.reloj.avanzar(6 * time.Minute)
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 401 {
		t.Errorf("sin mantenerla, termina con la completa: %d", r.estado)
	}

	// En un equipo sin confianza no se ofrece.
	b.cookies = map[string]*http.Cookie{}
	r = b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": correo, "password": claveDePrueba})
	desafio := r.texto("challengeId")
	b.pedir("POST", "/api/v1/auth/login/send", map[string]string{"challengeId": desafio, "channel": "email"})
	b.pedir("POST", "/api/v1/auth/login/verify", map[string]any{"challengeId": desafio, "code": b.codigoEnviadoA(correo), "trustDevice": false})
	if r := b.pedir("PUT", "/api/v1/session/personal", map[string]any{"keep": true}); r.codigo() != "Canal.Sesion.EquipoSinConfianza" {
		t.Errorf("equipo prestado: %d %s", r.estado, r.crudo)
	}
}

func ligarDocumento(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, time.Millisecond)
	b.publicarTextos(b.versionVigente())
	correo, contacto := correoNuevo("hugo"), correoNuevo("hugo.entidad")
	b.registrar(correo)
	coop, doc, persona := b.cooperativa("Entidad Ligada"), documentoNuevo(), uuid.New()
	b.habilitar(coop, doc, persona, time.Now().Add(-time.Hour), "enabled")
	b.erp.poner(persona, contacto, "")

	ligar := func(d Documento, a string) respuesta {
		t.Helper()
		r := b.pedir("POST", "/api/v1/me/document/start", map[string]string{"documentType": d.Tipo, "documentNumber": d.Numero})
		if r.estado != 200 {
			t.Fatalf("start: %d %s", r.estado, r.crudo)
		}
		id := r.texto("challengeId")
		if r := b.pedir("POST", "/api/v1/me/document/send", map[string]string{"challengeId": id, "channel": "email"}); r.estado != 202 {
			t.Fatalf("send: %d %s", r.estado, r.crudo)
		}
		if a == "" {
			return b.pedir("POST", "/api/v1/me/document/verify", map[string]string{"challengeId": id, "code": "123456"})
		}
		return b.pedir("POST", "/api/v1/me/document/verify", map[string]string{"challengeId": id, "code": b.codigoEnviadoA(a)})
	}
	if r := ligar(documentoNuevo(), ""); r.codigo() != "Canal.Codigo.Incorrecto" {
		t.Errorf("un documento desconocido responde igual: %s", r.crudo)
	}
	r := ligar(doc, contacto)
	permiso := r.texto("linkToken")
	if r.estado != 200 || permiso == "" || r.texto("entityName") != "Entidad Ligada" || len(r.cuerpo["legalTexts"].([]any)) != 2 {
		t.Fatalf("verify: %d %s", r.estado, r.crudo)
	}
	aceptadas := []map[string]any{{"kind": "Terms", "version": 2}, {"kind": "DataPolicy", "version": 1}}
	// El permiso es de la cuenta que lo pidió.
	sesion := b.cookies[CookieDeSesion]
	b.cookies = map[string]*http.Cookie{}
	b.registrar(correoNuevo("intruso"))
	if r := b.pedir("POST", "/api/v1/me/document/complete", map[string]any{"linkToken": permiso, "acceptances": aceptadas}); r.codigo() != "Canal.Permiso.Vencido" {
		t.Errorf("permiso de otra cuenta: %d %s", r.estado, r.crudo)
	}
	b.cookies = map[string]*http.Cookie{CookieDeSesion: sesion}
	if r := b.pedir("POST", "/api/v1/me/document/complete", map[string]any{"linkToken": permiso, "acceptances": aceptadas}); r.estado != 204 {
		t.Fatalf("complete: %d %s", r.estado, r.crudo)
	}
	yo := b.yo()
	cuenta := yo["account"].(map[string]any)
	if cuenta["hasDocument"] != true || cuenta["lastNames"] != "Prueba" || len(yo["tenants"].([]any)) != 1 || cuenta["loginEmailMasked"] != "h•••@c•••.test" {
		t.Errorf("con el documento ve su entidad y conserva su correo: %v", yo)
	}
	if a := b.cuentaDelCorreo(correo); a.Email == nil || *a.Email != correo {
		t.Errorf("el correo sigue siendo el suyo: %v", a.Email)
	}
	if r := b.pedir("POST", "/api/v1/me/document/start", map[string]string{"documentType": "CC", "documentNumber": "71000000"}); r.codigo() != "Canal.Documento.YaLigado" {
		t.Errorf("un documento por cuenta: %s", r.crudo)
	}

	// Otra persona que ya tiene su cuenta: hay que unirlas.
	b.cookies = map[string]*http.Cookie{}
	b.registrar(correoNuevo("hugo"))
	if r := ligar(doc, contacto); r.cuerpo["alreadyActive"] != true {
		t.Errorf("el documento ya tiene cuenta: %s", r.crudo)
	}
}

// anotar pone en Mis finanzas de la cuenta una cuenta, la categoría inicial «mercado», un gasto y un presupuesto.
func (b *banco) anotar(cuenta uuid.UUID, valor int, nota string) {
	b.t.Helper()
	fin, cat := uuid.New(), uuid.New()
	for _, q := range []struct {
		sql  string
		args []any
	}{
		{`INSERT INTO fin_accounts (account_id, id, name, kind, is_default, created_at, updated_at) VALUES ($1, $2, 'Efectivo', 'cash', true, now(), now())`, []any{cuenta, fin}},
		{`INSERT INTO fin_categories (account_id, id, kind, name, icon, color, system_code, created_at, updated_at) VALUES ($1, $2, 'expense', 'Mercado', 'cart', 'green', 'mercado', now(), now())`, []any{cuenta, cat}},
		{`INSERT INTO fin_entries (account_id, id, kind, amount, entry_date, fin_account_id, category_id, note, created_at, updated_at) VALUES ($1, $2, 'expense', $3, '2026-12-01', $4, $5, $6, now(), now())`, []any{cuenta, uuid.New(), valor, fin, cat, nota}},
		{`INSERT INTO fin_budgets (account_id, id, category_id, period, amount, created_at, updated_at) VALUES ($1, $2, $3, 'monthly', $4, now(), now())`, []any{cuenta, uuid.New(), cat, valor}},
		{`INSERT INTO fin_budget_alerts (account_id, budget_id, period_start, created_at) SELECT account_id, id, '2026-12-01', now() FROM fin_budgets WHERE account_id = $1`, []any{cuenta}},
		{`INSERT INTO fin_recurrences (account_id, id, kind, amount, fin_account_id, category_id, frequency, mode, starts_on, next_on, created_at, updated_at) VALUES ($1, $2, 'expense', $3, $4, $5, 'monthly', 'auto', '2026-12-01', '2027-01-01', now(), now())`, []any{cuenta, uuid.New(), valor, fin, cat}},
	} {
		if _, err := b.pool.Exec(context.Background(), q.sql, q.args...); err != nil {
			b.t.Fatalf("%s: %v", q.sql[:40], err)
		}
	}
}

func (b *banco) contar(sql string, args ...any) int {
	b.t.Helper()
	var n int
	if err := b.pool.QueryRow(context.Background(), sql, args...).Scan(&n); err != nil {
		b.t.Fatalf("%s: %v", sql, err)
	}
	return n
}

func (b *banco) unir(identificacion map[string]string, codigoA string) respuesta {
	b.t.Helper()
	if identificacion["currentPassword"] == "" {
		identificacion["currentPassword"] = claveDePrueba
	}
	r := b.pedir("POST", "/api/v1/me/merge/start", identificacion)
	if r.estado != 200 {
		return r
	}
	id := r.texto("challengeId")
	if r := b.pedir("POST", "/api/v1/me/merge/send", map[string]string{"challengeId": id, "channel": "email"}); r.estado != 202 {
		return r
	}
	return b.pedir("POST", "/api/v1/me/merge/verify", map[string]string{"challengeId": id, "code": b.codigoEnviadoA(codigoA)})
}

func unirCuentas(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, time.Millisecond)
	version := b.versionVigente()
	b.publicarTextos(version)
	// Una cuenta con documento, en su teléfono.
	coop, doc, persona, contacto := b.cooperativa("Entidad Unida"), documentoNuevo(), uuid.New(), correoNuevo("irene.entidad")
	b.habilitar(coop, doc, persona, time.Now().Add(-time.Hour), "enabled")
	b.erp.poner(persona, contacto, "")
	b.activar(doc, contacto, claveDePrueba)
	telefono := b.cookies
	conDocumento := b.cuentaDelCorreo(contacto)
	b.anotar(conDocumento.ID, 1000, "almuerzo")

	// Y otra que nació con el correo, en el computador, con la zona personal abierta.
	b.cookies = map[string]*http.Cookie{}
	correo := correoNuevo("irene")
	b.registrar(correo)
	b.pedir("PUT", "/api/v1/session/personal", map[string]any{"keep": true})
	conCorreo := b.cuentaDelCorreo(correo)
	b.anotar(conCorreo.ID, 250, "bus")
	vieja := b.cookies[CookieDeSesion]

	// No basta con encontrar la sesión abierta: una de las dos cuentas va a desaparecer.
	if r := b.unir(map[string]string{"documentType": doc.Tipo, "documentNumber": doc.Numero, "password": claveDePrueba, "currentPassword": "Errada2026x"},
		contacto); r.codigo() != "Canal.Clave.Incorrecta" {
		t.Errorf("la clave de la cuenta de la sesión: %d %s", r.estado, r.crudo)
	}
	quien := map[string]string{"documentType": doc.Tipo, "documentNumber": doc.Numero, "password": "Errada2026x"}
	if r := b.unir(quien, contacto); r.estado != 422 || r.codigo() != "Canal.Union.Invalida" {
		t.Errorf("la clave de la otra: %d %s", r.estado, r.crudo)
	}
	quien["password"] = claveDePrueba
	r := b.unir(quien, contacto)
	if r.estado != 200 || b.cookies[CookieDeSesion].Value == vieja.Value {
		t.Fatalf("unir: %d %s", r.estado, r.crudo)
	}

	// Queda la del documento, con lo de las dos.
	yo := b.yo()
	cuenta := yo["account"].(map[string]any)
	if cuenta["hasDocument"] != true || len(yo["tenants"].([]any)) != 1 || yo["platformLegalPending"] != false {
		t.Errorf("la cuenta que queda: %v", yo)
	}
	if p := yo["personal"].(map[string]any); p["kept"] != true || p["canKeep"] != true {
		t.Errorf("el equipo conserva la confianza y la zona personal abierta: %v", p)
	}
	id := conDocumento.ID
	if n := b.contar(`SELECT sum(amount)::int FROM fin_entries WHERE account_id = $1`, id); n != 1250 {
		t.Errorf("los movimientos de las dos: %d", n)
	}
	for sql, esperado := range map[string]int{
		`SELECT count(*) FROM fin_accounts WHERE account_id = $1`:                                2,
		`SELECT count(*) FROM fin_accounts WHERE account_id = $1 AND is_default`:                 1,
		`SELECT count(*) FROM fin_accounts WHERE account_id = $1 AND name = 'Efectivo (2)'`:      1,
		`SELECT count(*) FROM fin_categories WHERE account_id = $1`:                              1,
		`SELECT count(DISTINCT category_id) FROM fin_entries WHERE account_id = $1`:              1,
		`SELECT count(*) FROM fin_budgets WHERE account_id = $1 AND amount = 1000`:               1,
		`SELECT count(*) FROM fin_budgets WHERE account_id = $1`:                                 1,
		`SELECT count(*) FROM fin_budget_alerts WHERE account_id = $1`:                           1,
		`SELECT count(*) FROM fin_recurrences WHERE account_id = $1`:                             2,
		`SELECT count(*) FROM legal_acceptances WHERE account_id = $1 AND tenant_id IS NULL`:     2,
		`SELECT count(*) FROM accounts WHERE merged_into = $1 AND status = 'merged'`:             1,
		`SELECT count(*) FROM sessions WHERE account_id = $1 AND ended_at IS NULL`:               2,
		`SELECT count(*) FROM audit_log WHERE account_id = $1 AND action = 'Canal.Cuenta.Unida'`: 0,
	} {
		if n := b.contar(sql, id); n != esperado {
			t.Errorf("%s = %d, se esperaba %d", sql, n, esperado)
		}
	}
	if n := b.contar(`SELECT count(*) FROM audit_log WHERE subject = $1 AND action = 'Canal.Cuenta.Unida'`, id.String()); n != 1 {
		t.Errorf("la unión queda auditada: %d", n)
	}
	// La otra desaparece sin dejar nada de la persona, y su sesión se cierra; la del teléfono sigue.
	for _, tabla := range []string{"fin_entries", "fin_accounts", "fin_categories", "fin_budgets", "fin_recurrences", "devices"} {
		if n := b.contar(`SELECT count(*) FROM `+tabla+` WHERE account_id = $1`, conCorreo.ID); n != 0 {
			t.Errorf("%s de la que desaparece: %d", tabla, n)
		}
	}
	b.cookies = map[string]*http.Cookie{CookieDeSesion: vieja}
	if r := b.pedir("GET", "/api/v1/me", nil); r.estado != 401 {
		t.Errorf("la sesión de la cuenta que desapareció: %d", r.estado)
	}
	b.cookies = telefono
	if r := b.pedir("GET", "/api/v1/me", nil); r.estado != 200 {
		t.Errorf("la del teléfono es de la que queda y sigue abierta: %d", r.estado)
	}
	// La que queda ya tenía correo para ingresar: conserva el suyo y el otro queda libre.
	if n := b.contar(`SELECT count(*) FROM accounts WHERE login_email = $1`, correo); n != 0 {
		t.Errorf("el correo de la que desapareció queda libre: %d", n)
	}
	for _, c := range []string{contacto, correo} { // también al que ya no sirve
		esperar(t, func() bool {
			m, ok := b.correo.Ultimo(c)
			return ok && strings.Contains(m.Asunto, "Uniste")
		})
	}
}

func unionesNegadas(t *testing.T, pool *pgxpool.Pool) {
	b := nuevoBanco(t, pool, time.Millisecond)
	b.publicarTextos(b.versionVigente())
	coop := b.cooperativa("Entidad Dos Personas")
	var docs []Documento
	var correos []string
	for range 2 {
		d, persona, correo := documentoNuevo(), uuid.New(), correoNuevo("julio")
		b.habilitar(coop, d, persona, time.Now().Add(-time.Hour), "enabled")
		b.erp.poner(persona, correo, "")
		b.cookies = map[string]*http.Cookie{}
		b.activar(d, correo, claveDePrueba)
		docs, correos = append(docs, d), append(correos, correo)
	}
	if r := b.unir(map[string]string{"documentType": docs[0].Tipo, "documentNumber": docs[0].Numero, "password": claveDePrueba}, correos[0]); r.codigo() != "Canal.Union.DosDocumentos" {
		t.Errorf("dos personas: %d %s", r.estado, r.crudo)
	}
	if r := b.unir(map[string]string{"email": correos[1], "password": claveDePrueba}, correos[1]); r.codigo() != "Canal.Union.MismaCuenta" {
		t.Errorf("consigo misma: %d %s", r.estado, r.crudo)
	}
	if r := b.unir(map[string]string{"email": correoNuevo("nadie"), "password": claveDePrueba}, ""); r.codigo() != "Canal.Union.Invalida" {
		t.Errorf("una que no existe responde como clave errada: %d %s", r.estado, r.crudo)
	}
	// El código de una unión sólo lo usa quien la pidió.
	b.cookies = map[string]*http.Cookie{}
	correo := correoNuevo("karen")
	b.registrar(correo)
	r := b.pedir("POST", "/api/v1/me/merge/start", map[string]string{"email": correos[0], "password": claveDePrueba, "currentPassword": claveDePrueba})
	desafio := r.texto("challengeId")
	b.pedir("POST", "/api/v1/me/merge/send", map[string]string{"challengeId": desafio, "channel": "email"})
	b.cookies = map[string]*http.Cookie{}
	b.registrar(correoNuevo("intruso"))
	if r := b.pedir("POST", "/api/v1/me/merge/verify", map[string]string{"challengeId": desafio, "code": b.codigoEnviadoA(correos[0])}); r.codigo() != "Canal.Codigo.Vencido" {
		t.Errorf("con la sesión de otro: %d %s", r.estado, r.crudo)
	}
}

func eliminarCuenta(t *testing.T, pool *pgxpool.Pool) {
	ctx := context.Background()
	b := nuevoBanco(t, pool, time.Millisecond)
	b.publicarTextos(b.versionVigente())
	coop, doc, persona, correo := b.cooperativa("Entidad Borrada"), documentoNuevo(), uuid.New(), correoNuevo("lucia")
	b.habilitar(coop, doc, persona, time.Now().Add(-time.Hour), "enabled")
	b.erp.mu.Lock()
	b.erp.contactos[persona] = contactoConNombre("Lucía Inconfundible", correo)
	b.erp.mu.Unlock()
	b.activar(doc, correo, claveDePrueba)
	b.pedir("POST", "/api/v1/me/legal", map[string]any{"acceptances": versionDeTextos(b.versionVigente()), "adult": true})
	b.pedir("PUT", "/api/v1/session/personal", map[string]any{"keep": true})
	cuenta := b.cuentaDelCorreo(correo)
	b.anotar(cuenta.ID, 700, "nota-secreta")

	if r := b.pedir("POST", "/api/v1/me/deletion", map[string]string{"password": "Errada2026x"}); r.codigo() != "Canal.Clave.Incorrecta" {
		t.Errorf("la clave confirma: %d %s", r.estado, r.crudo)
	}
	r := b.pedir("POST", "/api/v1/me/deletion", map[string]string{"password": claveDePrueba})
	if r.estado != 200 || r.texto("dueAt") == "" || b.cookies[CookieDeSesion] != nil {
		t.Fatalf("eliminar: %d %s", r.estado, r.crudo)
	}
	if n := b.contar(`SELECT count(*) FROM sessions WHERE account_id = $1 AND ended_at IS NULL`, cuenta.ID); n != 0 {
		t.Errorf("sesiones abiertas: %d", n)
	}
	esperar(t, func() bool {
		m, ok := b.correo.Ultimo(correo)
		return ok && strings.Contains(m.Asunto, "eliminar tu cuenta")
	})

	// Durante el plazo entra sólo para recuperarla, llevarse lo suyo o salir.
	ingresar := func() {
		t.Helper()
		b.cookies = map[string]*http.Cookie{}
		r := b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": correo, "password": claveDePrueba})
		desafio := r.texto("challengeId")
		if desafio == "" {
			t.Fatalf("la confianza en los equipos se quitó, así que pide código: %d %s", r.estado, r.crudo)
		}
		b.pedir("POST", "/api/v1/auth/login/send", map[string]string{"challengeId": desafio, "channel": "email"})
		if r := b.pedir("POST", "/api/v1/auth/login/verify", map[string]any{"challengeId": desafio, "code": b.codigoEnviadoA(correo), "trustDevice": true}); r.estado != 200 {
			t.Fatalf("ingreso: %d %s", r.estado, r.crudo)
		}
	}
	ingresar()
	if yo := b.yo(); yo["deletion"] == nil {
		t.Errorf("le dice hasta cuándo: %v", yo)
	}
	for _, ruta := range []string{"/api/v1/prueba/personal", "/api/v1/prueba/acotada", "/api/v1/me/devices"} {
		if r := b.pedir("GET", ruta, nil); r.codigo() != ErrEnEliminacion.Codigo {
			t.Errorf("%s: %d %s", ruta, r.estado, r.crudo)
		}
	}
	if r := b.pedir("GET", "/api/v1/prueba/propio", nil); r.estado != 204 {
		t.Errorf("se lleva lo suyo: %d %s", r.estado, r.crudo)
	}
	b.reloj.avanzar(time.Minute)
	if r := b.pedir("POST", "/api/v1/me/deletion/cancel", map[string]any{}); r.estado != 204 {
		t.Fatalf("recuperar: %d %s", r.estado, r.crudo)
	}
	if r := b.pedir("GET", "/api/v1/prueba/personal", nil); r.estado != 204 {
		t.Errorf("recuperada, todo vuelve: %d %s", r.estado, r.crudo)
	}
	b.reloj.avanzar(31 * 24 * time.Hour)
	if n, err := b.s.SuprimirVencidas(ctx); err != nil || n != 0 {
		t.Fatalf("una recuperada no se suprime: %d %v", n, err)
	}

	ingresar()
	b.pedir("POST", "/api/v1/me/deletion", map[string]string{"password": claveDePrueba})
	b.reloj.avanzar(29 * 24 * time.Hour)
	if n, err := b.s.SuprimirVencidas(ctx); err != nil || n != 0 {
		t.Fatalf("antes del plazo no se toca: %d %v", n, err)
	}
	// Tampoco si le llega el turno con una lista vieja: la recuperó y volvió a pedirlo, con otro plazo.
	if ok, err := b.s.suprimir(ctx, cuenta.ID); err != nil || ok {
		t.Fatalf("el plazo se vuelve a mirar al suprimir: %v %v", ok, err)
	}
	// Un correo que usó antes no está en su cuenta: lo suyo se olvida por viejo.
	anterior := correoNuevo("lucia.antes")
	b.pedir("POST", "/api/v1/auth/recovery/start", map[string]string{"email": anterior})
	b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": anterior, "password": "Errada2026x"})
	if _, err := pool.Exec(ctx, `UPDATE otp_challenges SET created_at = created_at - interval '31 days' WHERE document_key = $1`, LlaveDeCorreo(anterior)); err != nil {
		t.Fatal(err)
	}
	b.reloj.avanzar(2 * 24 * time.Hour)
	if n, err := b.s.SuprimirVencidas(ctx); err != nil || n != 1 {
		t.Fatalf("suprimir: %d %v", n, err)
	}
	if n, err := b.s.SuprimirVencidas(ctx); err != nil || n != 0 {
		t.Errorf("una vez basta: %d %v", n, err)
	}

	// Nada de la persona queda en la base, salvo la habilitación de la entidad, que es del ERP.
	for _, dato := range []string{correo, doc.Numero, "Inconfundible", "nota-secreta"} {
		for _, donde := range columnasConTexto(t, pool, dato) {
			if donde != "enablements.document_number" {
				t.Errorf("%q sigue en %s", dato, donde)
			}
		}
	}
	for _, tabla := range []string{"fin_entries", "fin_accounts", "fin_categories", "fin_budgets", "fin_recurrences", "devices", "push_subscriptions",
		"notification_preferences"} {
		if n := b.contar(`SELECT count(*) FROM `+tabla+` WHERE account_id = $1`, cuenta.ID); n != 0 {
			t.Errorf("%s: quedan %d filas", tabla, n)
		}
	}
	if n := b.contar(`SELECT count(*) FROM legal_acceptances WHERE account_id = $1`, cuenta.ID); n != 4 {
		t.Errorf("la constancia de los textos aceptados se conserva: %d", n)
	}
	if n := b.contar(`SELECT count(*) FROM login_throttle WHERE document_key = $1`, LlaveDeCorreo(anterior)); n != 0 {
		t.Errorf("los intentos viejos se olvidan: %d", n)
	}
	for _, llave := range [][]byte{doc.Llave(), LlaveDeCorreo(correo), LlaveDeCorreo(anterior)} {
		if n := b.contar(`SELECT count(*) FROM otp_challenges WHERE document_key = $1`, llave); n != 0 {
			t.Errorf("un resumen del documento o del correo se puede adivinar: %d", n)
		}
	}
	if r := b.pedir("POST", "/api/v1/auth/login", map[string]string{"email": correo, "password": claveDePrueba}); r.codigo() != "Canal.Ingreso.Invalido" {
		t.Errorf("ya no existe: %d %s", r.estado, r.crudo)
	}
	// Y puede empezar de nuevo.
	b.cookies = map[string]*http.Cookie{}
	b.activar(doc, correo, claveDePrueba)
	if b.cuentaDelCorreo(correo).ID == cuenta.ID {
		t.Error("es una cuenta nueva")
	}
}

func contactoConNombre(nombres, correo string) (c erp.ContactoDeActivacion) {
	c.Nombres, c.Entrega.Correo, c.Correo.Disponible = nombres, &correo, true
	return c
}

// columnasConTexto busca un dato en todas las columnas de texto y JSON de la base.
func columnasConTexto(t *testing.T, pool *pgxpool.Pool, dato string) []string {
	t.Helper()
	ctx := context.Background()
	filas, err := pool.Query(ctx, `SELECT c.table_name, c.column_name FROM information_schema.columns c
		JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
		WHERE c.table_schema = 'public' AND c.data_type IN ('text', 'character varying', 'character', 'jsonb', 'json')`)
	if err != nil {
		t.Fatal(err)
	}
	type columna struct{ tabla, nombre string }
	var columnas []columna
	for filas.Next() {
		var c columna
		if err := filas.Scan(&c.tabla, &c.nombre); err != nil {
			t.Fatal(err)
		}
		columnas = append(columnas, c)
	}
	filas.Close()
	if len(columnas) < 30 {
		t.Fatalf("sólo se revisaron %d columnas", len(columnas))
	}
	var donde []string
	for _, c := range columnas {
		var hay bool
		if err := pool.QueryRow(ctx, fmt.Sprintf(`SELECT EXISTS (SELECT 1 FROM %q WHERE strpos(%q::text, $1) > 0)`, c.tabla, c.nombre), dato).Scan(&hay); err != nil {
			t.Fatal(err)
		}
		if hay {
			donde = append(donde, c.tabla+"."+c.nombre)
		}
	}
	return donde
}
