package mensajeria

import (
	"bufio"
	"context"
	"net"
	"strings"
	"testing"
	"time"
)

func TestEsLaPropiaMaquina(t *testing.T) {
	for host, quiere := range map[string]bool{
		"localhost": true, "LOCALHOST": true, "127.0.0.1": true, "::1": true,
		"smtp.ejemplo.test": false, "localhost.ejemplo.test": false, "10.0.0.5": false, "smtp4dev": false, "": false,
	} {
		if tiene := esLaPropiaMaquina(host); tiene != quiere {
			t.Errorf("esLaPropiaMaquina(%q) = %v; se esperaba %v", host, tiene, quiere)
		}
	}
}

// relevoSinTLS es un relevo mínimo que no ofrece STARTTLS; entrega por el canal lo que recibió en DATA.
func relevoSinTLS(t *testing.T) (int, <-chan string) {
	t.Helper()
	escucha, err := net.Listen("tcp", "127.0.0.1:0")
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = escucha.Close() })
	recibido := make(chan string, 1)
	go func() {
		c, err := escucha.Accept()
		if err != nil {
			return
		}
		defer c.Close()
		_ = c.SetDeadline(time.Now().Add(10 * time.Second))
		lector := bufio.NewReader(c)
		decir := func(s string) { _, _ = c.Write([]byte(s + "\r\n")) }
		decir("220 relevo")
		for {
			linea, err := lector.ReadString('\n')
			if err != nil {
				return
			}
			switch orden := strings.ToUpper(strings.TrimSpace(linea)); {
			case orden == "DATA":
				decir("354 adelante")
				var cuerpo strings.Builder
				for {
					l, err := lector.ReadString('\n')
					if err != nil || strings.TrimSpace(l) == "." {
						break
					}
					cuerpo.WriteString(l)
				}
				recibido <- cuerpo.String()
				decir("250 recibido")
			case orden == "QUIT":
				decir("221 adiós")
				return
			default:
				decir("250 bien")
			}
		}
	}()
	return escucha.Addr().(*net.TCPAddr).Port, recibido
}

func TestSMTP_sinTLS_sóloEnLaPropiaMáquina(t *testing.T) {
	puerto, recibido := relevoSinTLS(t)
	s := NuevoSMTP(ConfigSMTP{Host: "127.0.0.1", Puerto: puerto, Remitente: "canal@ejemplo.test"})
	if err := s.Enviar(context.Background(), Mensaje{Canal: Correo, Destino: "ana@ejemplo.test", Asunto: "Tu código", Texto: "123456"}); err != nil {
		t.Fatalf("al relevo de la propia máquina sí se envía: %v", err)
	}
	if cuerpo := <-recibido; !strings.Contains(cuerpo, "123456") {
		t.Errorf("el relevo no recibió el texto: %q", cuerpo)
	}
}
