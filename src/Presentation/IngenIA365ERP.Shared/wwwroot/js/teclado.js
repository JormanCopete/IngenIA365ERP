// Feature 022 (T050; FR-001 a FR-006, FR-010 a FR-012). La capa de teclado de toda la aplicación.
//
// Es un global (window.ingeniaTeclado), no un módulo ES: se carga UNA vez, con huella, desde App.razor (@Assets) y desde el
// index.html de la app MAUI, como pos.js. No decide reglas de negocio: mueve el foco, muestra ayudas y avisa teclas al .NET.
//
// - Enter avanza: Enter pasa al siguiente campo de la ZONA (el ancestro con data-zona-teclado, el diálogo abierto o la página) y
//   Shift+Enter al anterior. En el último campo lleva al elemento de data-siguiente de la zona o, si no hay, a su botón principal
//   (data-principal o el primer .e-primary); Enter sobre un botón lo ejecuta el navegador (Q4: nadie confirma por accidente).
//   No actúa si la preferencia está apagada (Q3), si el evento ya fue prevenido, en áreas de texto, editores, grillas, listas
//   abiertas (aria-expanded="true"), con Alt/Ctrl/Meta, ni en un campo con data-enter="propio" o con manejador de teclado de
//   Blazor (defensa ante un campo que se olvidó marcar). Escucha en window, en burbuja: corre después de Blazor y Syncfusion.
// - Selección al entrar: al llegar a un campo de texto o valor por teclado, su contenido queda seleccionado (FR-005). Un campo de
//   valor (data-valor) también al entrar con clic (036): lo que se digita reemplaza el valor. El segundo clic pone el cursor donde
//   se hizo y arrastrar para escoger una parte la respeta.
// - Ayuda F1: muestra junto al campo enfocado el texto de data-ayuda (del campo o de su envoltorio) o una ayuda genérica con la
//   etiqueta, el tipo de campo y sus teclas. Esc, F1 o salir del campo la cierran; ese Esc no llega a la pantalla.
// - data-prevenir="ArrowUp ArrowDown Enter": previene esas teclas en el campo sin detener el evento (Blazor lo sigue recibiendo).
// - data-lector="#campo-de-producto" (2026-11-12): en un campo de cantidad, una ráfaga del lector de códigos (8 dígitos o más, menos de
//   30 ms entre uno y otro, como en pos.js) terminada en Enter no es una cantidad: el campo vuelve a lo que tenía y la lectura se escribe
//   en el campo de producto con su Enter. Así la segunda lectura no queda como una cantidad enorme si el foco se quedó en la línea.
// - Tabla de datos del kit (036): en una TablaDeDatos que abre su fila (data-abrir), Enter sobre una fila la abre, como el doble clic.
//   Syncfusion lo usaba para bajar a la fila siguiente; las flechas lo siguen haciendo.
// - Lista corta del kit (036, T416): en un CampoLista cerrado, Enter pasa al campo siguiente, como en un select; Syncfusion la abría.
//   Se abre con Alt+↓ o escribiendo, y abierta Enter elige.
// - Atajos de pantalla: registrar(ref, teclas) apila; el último registro decide primero. Las F y las combinaciones con Ctrl se
//   avisan siempre; Enter y Supr sólo fuera de un campo editable; Esc sólo si no hay una lista, un diálogo o la ayuda abiertos.
// - Líneas de un documento (2026-11-23, pedido del dueño): en una zona con data-linea y data-siguiente (la fila de remisiones,
//   cotizaciones, ventas y compras), Tab en el último campo hace lo mismo que Enter: vuelve al campo de producto. Así el recorrido
//   producto → cantidad → precio → descuento → producto es igual con Enter y con Tab; Shift+Tab sigue devolviendo.
// - Diálogos (036, hallazgos de la etapa 1): Esc con un diálogo abierto y el cursor todavía afuera se le pasa al diálogo de encima; y
//   lo que toma el cursor mientras un diálogo se cierra lo conserva cuando el diálogo termina de cerrarse (ver «diálogos que se cierran»).
//   En el diálogo que lleve data-enter-solo-avanza (el de persona), Enter en un campo sólo avanza: se descarta el clic con que el
//   SfDialog pulsaba además su botón principal (ver «Enter sólo avanza en el diálogo»).
// - data-sin-rebote (036, T446): en el botón o la barra que lo lleve, un Enter sostenido o pegado al que trajo el cursor no hace nada.
// El interop se prueba a mano: no hay pruebas de navegador en el repositorio.
(function () {
    const CAMPOS = 'input, select, textarea, [contenteditable="true"], [role="combobox"], [role="spinbutton"], [role="textbox"]';
    const TIPOS_SIN_CAMPO = new Set(['hidden', 'button', 'submit', 'reset', 'image', 'file', 'range', 'color']);
    const TIPOS_DE_TEXTO = new Set(['text', 'search', 'number', 'tel', 'email', 'url', '']);
    const NO_ENTER = '.e-grid, .e-richtexteditor, .e-rte-content, [data-enter="propio"]';
    const EDITABLES = 'input, select, textarea, [contenteditable="true"], [role="combobox"], [role="textbox"], [role="spinbutton"]';
    const INTERACTIVOS = 'input, select, textarea, button, a[href], [contenteditable="true"], [role="combobox"], [role="option"], [role="button"]';

    const estado = { enterAvanza: true };
    const pila = [];
    let siguienteId = 1;
    let porTeclado = false;
    let globo = null;
    let globoDe = null;

    // ------------------------------------------------------------------------------------- utilidades --

    function visible(el) {
        if (!el || !el.isConnected) return false;
        if (!(el.offsetWidth || el.offsetHeight || el.getClientRects().length)) return false;
        const estilo = window.getComputedStyle(el);
        return estilo.visibility !== 'hidden' && estilo.display !== 'none';
    }

    function esCampo(el) {
        if (!el || !el.matches || !el.matches(CAMPOS)) return false;
        if (el.disabled || el.getAttribute('aria-disabled') === 'true') return false;
        if (el.tabIndex < 0) return false;
        if (el.tagName === 'INPUT' && TIPOS_SIN_CAMPO.has((el.type || '').toLowerCase())) return false;
        // Sólo lectura no es un campo para digitar, salvo las listas de Syncfusion, que se abren y eligen con el teclado.
        if (el.readOnly && el.getAttribute('role') !== 'combobox' && !el.classList.contains('e-dropdownlist')) return false;
        return visible(el);
    }

    function zonaDe(el) {
        return el.closest('[data-zona-teclado]')
            || el.closest('.e-dialog, [role="dialog"]')
            || el.closest('.pagina, form')
            || document.body;
    }

    function camposDe(zona) {
        return Array.from(zona.querySelectorAll(CAMPOS)).filter(esCampo);
    }

    /** El manejador de teclado de Blazor del elemento, si lo tiene (Blazor guarda sus manejadores en una propiedad _blazorEvents_N). */
    function tieneTeclasDeBlazor(el) {
        for (const clave of Object.keys(el)) {
            if (!clave.startsWith('_blazorEvents_')) continue;
            const info = el[clave];
            const h = info && info.handlers;
            if (h && (h.keydown || h.keyup || h.keypress)) return true;
        }
        return false;
    }

    function hayListaAbierta(el) {
        return el.getAttribute('aria-expanded') === 'true';
    }

    function hayCapaAbierta() {
        if (globo && globo.hidden === false) return true;
        const activo = document.activeElement;
        if (activo && activo.getAttribute && activo.getAttribute('aria-expanded') === 'true') return true;
        return Array.from(document.querySelectorAll('.e-popup-open, .e-dialog')).some(visible);
    }

    let saldosSeguidos = null;

    /** Baja la caja que contiene la fila hasta que se vea entera, sin esconder la línea bajo el encabezado. No hace nada si falta más de «maximo». */
    function bajarHasta(fila, linea, maximo) {
        let caja = fila.parentElement;
        while (caja && caja !== document.body && !(caja.scrollHeight > caja.clientHeight && /auto|scroll/.test(window.getComputedStyle(caja).overflowY))) caja = caja.parentElement;
        if (!caja || caja === document.body) return;
        const arriba = caja.getBoundingClientRect().top + caja.clientTop;
        const falta = fila.getBoundingClientRect().bottom - (arriba + caja.clientHeight);
        if (falta <= 0 || falta > maximo) return;
        const encabezado = fila.closest('table').tHead;
        const libre = linea.getBoundingClientRect().top - arriba - (encabezado ? encabezado.offsetHeight : 0);
        // Con la última línea se llega al final de la caja, no sólo al borde de la fila.
        const pedido = fila.nextElementSibling ? Math.ceil(falta) : caja.scrollHeight;
        if (libre > 0) caja.scrollTop += Math.min(pedido, libre);
    }

    function enfocarElemento(el, seleccionar) {
        if (!el) return false;
        el.focus();
        if (seleccionar !== false && typeof el.select === 'function' && el.tagName === 'INPUT' && TIPOS_DE_TEXTO.has((el.type || '').toLowerCase())) {
            try { el.select(); } catch (err) { /* algunos tipos no admiten select() */ }
        }
        return document.activeElement === el;
    }

    function botonPrincipal(zona) {
        const marcado = Array.from(zona.querySelectorAll('[data-principal]')).find(b => visible(b) && !b.disabled);
        if (marcado) return marcado;
        return Array.from(zona.querySelectorAll('button.e-primary, a.e-btn.e-primary')).find(b => visible(b) && !b.disabled) || null;
    }

    function destinoAlTerminar(zona) {
        const selector = zona.getAttribute && zona.getAttribute('data-siguiente');
        if (selector) {
            const destino = document.querySelector(selector);
            if (destino && visible(destino)) {
                if (esCampo(destino) || destino.tabIndex >= 0) return destino;
                const primero = camposDe(destino)[0] || destino.querySelector('button, [tabindex="0"]');
                if (primero) return primero;
            }
        }
        return botonPrincipal(zona);
    }

    // ------------------------------------------------------------------------------------ Enter avanza --

    function avanzar(desde, atras) {
        const zona = zonaDe(desde);
        const campos = camposDe(zona);
        let i = campos.indexOf(desde);
        if (i < 0) return false;
        // Un grupo de radios es un solo campo.
        const grupo = desde.type === 'radio' && desde.name ? desde.name : null;
        do { i += atras ? -1 : 1; } while (grupo && i >= 0 && i < campos.length && campos[i].type === 'radio' && campos[i].name === grupo);
        if (i >= 0 && i < campos.length) return enfocarElemento(campos[i]);
        if (atras) return false;
        const destino = destinoAlTerminar(zona);
        return destino ? enfocarElemento(destino) : false;
    }

    // 036 (T416, hallazgo de Productos con el kit): la lista corta del kit (CampoLista, un SfDropDownList) abría su lista con Enter.
    // Syncfusion atiende la tecla en su envoltorio (role=combobox), la cancela y abre la lista antes de que llegue a alPulsarEnter, y
    // el envoltorio tiene además un manejador de Blazor. Con «Enter avanza», Enter en la lista cerrada pasa al campo siguiente, como
    // en un select; la lista se abre con Alt+↓ o escribiendo, y con la lista abierta Enter elige (lo hace Syncfusion). Va en captura
    // y detiene el evento: Syncfusion y Blazor no reciben ese Enter. Si no hay a dónde avanzar (la última lista de una zona sin botón
    // principal), Enter no hace nada, como en un select (revisión del #505). Sólo en el kit: las listas de Syncfusion escritas directo
    // en las pantallas de hoy no cambian.
    function listaDelKitAbierta(el) {
        if (hayListaAbierta(el)) return true;
        const entrada = el.querySelector('input[id]');
        const lista = entrada ? document.getElementById(entrada.id + '_popup') : null;
        return !!lista && lista.classList.contains('e-popup-open');
    }
    function alPulsarEnterEnListaDelKit(e) {
        if (e.key !== 'Enter' || e.defaultPrevented || e.isComposing || e.altKey || e.ctrlKey || e.metaKey || !estado.enterAvanza) return;
        const el = e.target;
        if (!(el instanceof Element) || !el.matches('.kit-campo .e-ddl[role="combobox"]') || !esCampo(el)) return;
        if (el.closest(NO_ENTER) || listaDelKitAbierta(el)) return;
        avanzar(el, e.shiftKey);
        e.preventDefault();
        e.stopPropagation();
    }
    window.addEventListener('keydown', alPulsarEnterEnListaDelKit, true);

    // 036 (prueba del catálogo en Windows): Alt+↓ abre la lista o el calendario del kit, pero el navegador además puede bajar la página
    // una pantalla, y Syncfusion cierra la lista cuando la página se mueve. Se vio en Windows con el navegador de las pruebas;
    // con Alt simulado como tecla de sistema, que es como llega del teclado, no pasó. Se cancela sólo el desplazamiento; la tecla sigue.
    window.addEventListener('keydown', (e) => {
        if (!e.altKey || (e.key !== 'ArrowDown' && e.key !== 'ArrowUp')) return;
        // El select de las líneas (CampoListaDeLinea) lo abre el navegador con esa misma tecla: no se cancela.
        if (e.target instanceof Element && e.target.tagName !== 'SELECT' && e.target.closest('.kit-campo')) e.preventDefault();
    }, true);

    function alPulsarEnter(e) {
        if (e.key !== 'Enter' || e.defaultPrevented || e.isComposing) return;
        if (e.altKey || e.ctrlKey || e.metaKey) return;
        if (!estado.enterAvanza) return;
        const el = e.target;
        if (!(el instanceof Element) || !esCampo(el)) return;
        if (el.tagName === 'TEXTAREA' || el.isContentEditable) return;
        if (el.closest(NO_ENTER)) return;
        if (hayListaAbierta(el)) return;
        // data-enter="avanza": el campo tiene teclas propias pero no usa Enter. Sin marca y con manejador de Blazor, no se toca.
        if (el.getAttribute('data-enter') !== 'avanza' && tieneTeclasDeBlazor(el)) return;
        if (avanzar(el, e.shiftKey)) e.preventDefault();
    }

    // 036 (hallazgo de la etapa 3): Enter sobre una fila de una tabla de datos que abre su fila hace el doble clic de esa fila. Va en
    // captura y antes que las escuchas de abajo, para que ni Syncfusion (bajaría de fila) ni un atajo de la pantalla reciban ese Enter.
    // Un control dentro de una celda (un botón como «Estado» o «Borrar», un enlace, un campo) es suyo: Enter o el doble clic sobre él
    // lo usan a él y no abren la fila (revisión del #505).
    const CELDA_QUE_ABRE = '.kit-tabla-datos[data-abrir] .e-gridcontent td.e-rowcell';
    const CONTROL_DE_CELDA = 'button, a[href], input, select, textarea, [role="button"], [contenteditable="true"]';
    function controlDeCeldaQueAbre(el) {
        const control = el instanceof Element ? el.closest(CONTROL_DE_CELDA) : null;
        return !!control && !!control.closest(CELDA_QUE_ABRE);
    }

    function abrirFilaConEnter(e) {
        if (e.key !== 'Enter' || e.defaultPrevented || e.isComposing || e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
        const celda = e.target instanceof Element ? e.target.closest(CELDA_QUE_ABRE) : null;
        if (!celda || controlDeCeldaQueAbre(e.target)) return;
        porTeclado = true;
        e.preventDefault();
        e.stopImmediatePropagation();
        celda.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, cancelable: true }));
    }
    window.addEventListener('keydown', abrirFilaConEnter, true);
    // El doble clic sobre un control de la celda no llega a la tabla, que abriría la fila; el control recibe sus clics como siempre.
    window.addEventListener('dblclick', function (e) { if (controlDeCeldaQueAbre(e.target)) e.stopPropagation(); }, true);

    // --------------------------------------------------------------------------------- ayuda de campo --

    function textoPropio(nodo) {
        let texto = '';
        for (const hijo of nodo.childNodes) {
            if (hijo.nodeType === Node.TEXT_NODE) texto += hijo.textContent;
            else if (hijo.nodeType === Node.ELEMENT_NODE && !hijo.matches(EDITABLES + ', button, .e-input-group, ul, table') && !hijo.querySelector(EDITABLES)) texto += hijo.textContent;
        }
        return texto.replace(/\s+/g, ' ').replace(/\s*\*\s*$/, ' *').trim();
    }

    function etiquetaDe(el) {
        const propia = el.getAttribute('aria-label');
        if (propia) return propia;
        const etiqueta = (el.labels && el.labels[0]) || el.closest('label, .campo');
        if (etiqueta) {
            const t = textoPropio(etiqueta);
            if (t) return t;
        }
        return el.getAttribute('placeholder') || el.getAttribute('title') || '';
    }

    function clase(el) {
        if (el.getAttribute('data-valor') !== null || el.getAttribute('inputmode') === 'decimal') return 'valor';
        if (el.tagName === 'SELECT' || el.getAttribute('role') === 'combobox') return 'lista';
        if (el.tagName === 'TEXTAREA') return 'texto-largo';
        const tipo = (el.type || '').toLowerCase();
        if (tipo === 'checkbox' || tipo === 'radio') return 'casilla';
        if (tipo === 'date' || el.classList.contains('e-datepicker')) return 'fecha';
        if (tipo === 'number') return 'numero';
        return 'texto';
    }

    const GENERICAS = {
        'valor': 'Escriba el número sin separar los miles (50000). El punto, como la coma, es el decimal (12.5).',
        'numero': 'Escriba el número; ↑ ↓ lo suben o bajan de a uno.',
        'fecha': 'Escriba la fecha (día, mes y año) o use ↑ ↓ sobre cada parte.',
        'lista': 'Escriba la primera letra de la opción o use ↑ ↓ para recorrerlas.',
        'casilla': 'Espacio la marca o la desmarca.',
        'texto-largo': 'Puede escribir varias líneas: aquí Enter hace un salto de línea; Tab pasa al siguiente campo.',
        'texto': 'Escriba el dato.',
    };

    function teclasDe(el, tipo) {
        const teclas = [];
        if (tipo !== 'texto-largo' && estado.enterAvanza && !el.closest('[data-enter="propio"]')) teclas.push('Enter: siguiente campo', 'Shift+Enter: anterior');
        teclas.push('Tab: siguiente', 'Esc: cerrar esta ayuda');
        return teclas;
    }

    function crearGlobo() {
        globo = document.createElement('div');
        globo.className = 'ayuda-de-campo';
        globo.setAttribute('role', 'tooltip');
        globo.id = 'ayuda-de-campo';
        globo.hidden = true;
        document.body.appendChild(globo);
        return globo;
    }

    function mostrarAyuda(el) {
        const g = globo || crearGlobo();
        const envoltorio = el.closest('[data-ayuda]');
        const propia = envoltorio && envoltorio.getAttribute('data-ayuda');
        const tipo = clase(el);
        const titulo = etiquetaDe(el);
        g.replaceChildren();
        if (titulo) {
            const t = document.createElement('div');
            t.className = 'ayuda-de-campo-titulo';
            t.textContent = titulo;
            g.appendChild(t);
        }
        const p = document.createElement('div');
        p.className = 'ayuda-de-campo-texto';
        p.textContent = propia || GENERICAS[tipo] || GENERICAS.texto;
        g.appendChild(p);
        const k = document.createElement('div');
        k.className = 'ayuda-de-campo-teclas';
        k.textContent = teclasDe(el, tipo).join(' · ');
        g.appendChild(k);

        g.hidden = false;
        const r = el.getBoundingClientRect();
        const ancho = Math.min(360, window.innerWidth - 16);
        g.style.maxWidth = ancho + 'px';
        let izquierda = Math.max(8, Math.min(r.left, window.innerWidth - ancho - 8));
        let arriba = r.bottom + 6;
        const alto = g.offsetHeight;
        if (arriba + alto > window.innerHeight - 8) arriba = Math.max(8, r.top - alto - 6);
        g.style.left = (izquierda + window.scrollX) + 'px';
        g.style.top = (arriba + window.scrollY) + 'px';
        el.setAttribute('aria-describedby', 'ayuda-de-campo');
        globoDe = el;
    }

    function cerrarAyuda() {
        if (!globo || globo.hidden) return false;
        globo.hidden = true;
        if (globoDe && globoDe.getAttribute('aria-describedby') === 'ayuda-de-campo') globoDe.removeAttribute('aria-describedby');
        globoDe = null;
        return true;
    }

    // ---------------------------------------------------------------------------------- atajos de pantalla --

    function nombreDeTecla(e) {
        let nombre = e.key;
        if (nombre === 'Del') nombre = 'Delete';
        if (nombre === 'Esc') nombre = 'Escape';
        if (nombre && nombre.length === 1) nombre = nombre.toUpperCase();
        const partes = [];
        if (e.ctrlKey) partes.push('Ctrl');
        if (e.altKey) partes.push('Alt');
        if (e.shiftKey && (e.ctrlKey || e.altKey || /^F\d{1,2}$/.test(nombre))) partes.push('Shift');
        partes.push(nombre);
        return partes.join('+');
    }

    function puedeAvisar(nombre, e) {
        const el = e.target instanceof Element ? e.target : null;
        // 036 (T446): en la tabla de detalle del kit, Enter es de la fila (la elige o la abre) y no del atajo de la pantalla.
        if (nombre === 'Enter' && el && el.closest('.kit-tabla-detalle tr[data-enter="propio"]')) return false;
        if (nombre === 'Enter' || nombre === 'Delete') return !el || !el.closest(INTERACTIVOS);
        if (nombre === 'Escape') return !hayCapaAbierta();
        return true;
    }

    function alPulsarAtajo(e) {
        if (!pila.length || e.defaultPrevented) return;
        const nombre = nombreDeTecla(e);
        for (let i = pila.length - 1; i >= 0; i--) {
            const registro = pila[i];
            if (!registro.teclas.has(nombre)) continue;
            if (!puedeAvisar(nombre, e)) return;
            e.preventDefault();
            e.stopPropagation();
            // 2026-11-23 (pedido del dueño): una tecla de atajo sostenida no se repite (F10 sostenido cobraba dos veces en la caja).
            if (e.repeat) return;
            registro.dotnet.invokeMethodAsync('Tecla', nombre).catch(err => console.warn('No se pudo avisar la tecla ' + nombre + '.', err));
            return;
        }
    }

    // ------------------------------------------------------------------------ el lector en una cantidad --

    const LECTOR_RAFAGA_MS = 30;
    const LECTOR_MINIMO = 8;
    const lector = { campo: null, texto: '', ultima: 0, valorAntes: null };

    /** Atiende la tecla si el campo tiene data-lector; true si era el Enter de una lectura y ya la llevó al campo de producto. */
    function alPulsarEnCampoConLector(e) {
        const el = e.target instanceof HTMLInputElement ? e.target : null;
        if (!el || !el.hasAttribute('data-lector')) return false;
        const ahora = performance.now();
        if (e.key === 'Enter') {
            const esLectura = lector.campo === el && /^\d+$/.test(lector.texto) && lector.texto.length >= LECTOR_MINIMO
                && ahora - lector.ultima < LECTOR_RAFAGA_MS * 3;
            const texto = lector.texto;
            const antes = lector.valorAntes;
            lector.campo = null;
            lector.texto = '';
            if (!esLectura) return false;
            const destino = document.querySelector(el.getAttribute('data-lector'));
            if (!(destino instanceof HTMLInputElement) || destino.disabled) return false;
            e.preventDefault();
            e.stopImmediatePropagation();
            el.value = antes === null ? '' : antes;
            destino.focus();
            destino.value = texto;
            destino.dispatchEvent(new Event('input', { bubbles: true }));
            destino.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true, cancelable: true }));
            return true;
        }
        if (e.key && e.key.length === 1 && !e.ctrlKey && !e.altKey && !e.metaKey) {
            if (lector.campo === el && ahora - lector.ultima < LECTOR_RAFAGA_MS) {
                lector.texto += e.key;
            } else {
                lector.campo = el;
                lector.texto = e.key;
                lector.valorAntes = el.value;
            }
            lector.ultima = ahora;
        }
        return false;
    }

    // ------------------------------------------------------------------------------- diálogos que se cierran --
    // 036 (hallazgos de la etapa 1), dos cosas del SfDialog de Syncfusion (y del Dialogo del kit, que lo envuelve):
    // - Esc lo atiende el diálogo sólo con el cursor adentro, y el diálogo lo toma al terminar de abrirse (unos 400 ms); la pantalla no lo
    //   recibe con un diálogo abierto. Entretanto Esc no hacía nada: ahora se le pasa al diálogo de encima, que decide como siempre.
    // - Al terminar de cerrarse (otros 400 ms), el diálogo le quita el cursor a lo que lo tenga y lo devuelve a lo que tenía al abrirse.
    //   Si entretanto la persona ya lo llevó a otro lado (F2 apenas cerrado con Esc), se lo quitaba y lo que digitaba después se perdía.
    //   Si el cursor ya está fuera del diálogo que se cierra, se queda donde está. Además, lo que lo tomó después de empezar el cierre y lo
    //   pierde sin que nadie lo pida lo recupera (alPerderElCursor). El cierre empieza cuando el diálogo pierde «e-popup-open», cuando
    //   Blazor lo saca del documento (así cierran los que dependen de Visible) o cuando se le pasa Esc.
    const OTRA_CAPA = '.e-popup-open:not(.e-dialog, .e-tooltip-wrap, .e-toolbar-pop)';
    const CIERRE_MS = 1000;
    const tomadoEn = new WeakMap();
    let cierreDesde = -Infinity;
    let pasandoEsc = false;

    function dialogoDeEncima() {
        return Array.from(document.querySelectorAll('.e-dialog.e-popup-open')).filter(visible).pop() || null;
    }

    /** Esc con el cursor fuera del diálogo abierto: se lo pasa al diálogo, como si el cursor ya estuviera adentro. */
    function pasarEscAlDialogo(e) {
        if (pasandoEsc || !e.isTrusted || e.defaultPrevented) return false;
        const dialogo = dialogoDeEncima();
        const activo = document.activeElement;
        if (!dialogo || dialogo.contains(activo) || document.querySelector(OTRA_CAPA)) return false;
        if (activo && activo.getAttribute && activo.getAttribute('aria-expanded') === 'true') return false;
        const copia = new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true, cancelable: true });
        Object.defineProperty(copia, 'keyCode', { get: function () { return 27; } });
        pasandoEsc = true;
        cierreDesde = performance.now();
        try { dialogo.dispatchEvent(copia); } finally { pasandoEsc = false; }
        return true;
    }

    function esDialogoQueSeVa(nodo) {
        return nodo.nodeType === 1 && (nodo.classList.contains('e-dialog') || nodo.classList.contains('e-dlg-container') || !!nodo.querySelector('.e-dialog'));
    }

    new MutationObserver(function (cambios) {
        for (const c of cambios) {
            if (c.type === 'attributes') {
                const el = c.target;
                if (el.classList.contains('e-dialog') && el.classList.contains('e-popup-open')) cuidarElCierre();
                if (el.classList.contains('e-dialog') && !el.classList.contains('e-popup-open') && (c.oldValue || '').includes('e-popup-open'))
                    cierreDesde = performance.now();
            } else if (Array.prototype.some.call(c.removedNodes, esDialogoQueSeVa)) {
                cierreDesde = performance.now();
            }
        }
    }).observe(document.documentElement, { attributes: true, attributeFilter: ['class'], attributeOldValue: true, childList: true, subtree: true });

    /** Si el campo tomó el cursor después de empezar el cierre de un diálogo (y no es del que se va). */
    function tomadoDuranteElCierre(el) {
        return el instanceof HTMLElement && performance.now() - cierreDesde <= CIERRE_MS
            && (tomadoEn.get(el) ?? -Infinity) >= cierreDesde && !el.closest('.e-dialog:not(.e-popup-open)');
    }

    /**
     * El diálogo no devuelve el cursor si ya está en otro campo, lo haya llevado la persona o la pantalla. Se mira dónde está y no cuándo
     * llegó: al elegir en una ventana (F2, F7 y F8 del comprobante), la pantalla lo pone en el campo siguiente unos milisegundos antes de
     * que el diálogo empiece a cerrarse, y por la hora parecía que ya estaba ahí (2026-12-16). Recuperarlo después no alcanza: al quitárselo a medio
     * escribir, la pantalla lee lo que va («1.5») y lo reescribe, y lo que sigue cae encima (en la factura, «1.500» quedaba en «500»).
     * popupCloseHandler es interno de Syncfusion 33.2.8: si cambia de nombre, queda la recuperación de abajo.
     */
    function cuidarElCierre() {
        for (const d of Object.values(window.sfBlazor?.instances ?? {})) {
            if (!d || d.cierreCuidado || typeof d.popupCloseHandler !== 'function') continue;
            const devolverElCursor = d.popupCloseHandler;
            d.cierreCuidado = true;
            d.popupCloseHandler = function () { if (!elCursorYaSalio(this.dlgContainer, this.element)) devolverElCursor.call(this); };
        }
    }

    /** Si el cursor está en un campo o botón fuera del diálogo que se cierra (y no en la página, que es no estar en ninguno). */
    function elCursorYaSalio(...delDialogo) {
        const activo = document.activeElement;
        return activo instanceof HTMLElement && activo !== document.body && !delDialogo.some(function (d) { return d && d.contains(activo); })
            && !activo.closest('.e-dialog:not(.e-popup-open)');
    }

    /** Un campo que tomó el cursor durante el cierre y lo pierde sin que nadie lo pida (relatedTarget nulo): lo recupera. */
    function alPerderElCursor(e) {
        const el = e.target;
        if (e.relatedTarget || !tomadoDuranteElCierre(el)) return;
        queueMicrotask(function () {
            if (document.activeElement !== el && el.isConnected && visible(el)) el.focus({ preventScroll: true });
        });
    }

    // ------------------------------------------------------------------------------------- escuchas --

    window.addEventListener('keydown', function (e) {
        porTeclado = true;
        if (alPulsarEnCampoConLector(e)) return;
        // La ayuda abierta se cierra con Esc antes que nada, y ese Esc no llega a la pantalla.
        if (e.key === 'Escape' && cerrarAyuda()) { e.preventDefault(); e.stopImmediatePropagation(); return; }
        if (e.key === 'Escape' && pasarEscAlDialogo(e)) { e.preventDefault(); e.stopImmediatePropagation(); return; }
        if (e.key === 'F1' && !e.ctrlKey && !e.altKey && !e.metaKey) {
            e.preventDefault();
            e.stopImmediatePropagation();
            const activo = document.activeElement;
            if (globoDe && globoDe === activo) { cerrarAyuda(); return; }
            if (activo && activo !== document.body && (esCampo(activo) || activo.closest('[data-ayuda]'))) mostrarAyuda(activo);
            return;
        }
        const el = e.target instanceof Element ? e.target : null;
        const prevenir = el && el.closest('[data-prevenir]');
        if (prevenir && prevenir.getAttribute('data-prevenir').split(/\s+/).includes(e.key)) e.preventDefault();
        alPulsarAtajo(e);
    }, true);

    window.addEventListener('keydown', alPulsarEnter, false);

    // ------------------------------------------------------------------- Enter sólo avanza en el diálogo --
    // 036 (hallazgo de la etapa 1, Personas): con cada Enter en un campo, el SfDialog pulsa por su cuenta el botón principal de su pie
    // (un clic sintético, element.click(), en un setTimeout de 0 a 100 ms), y «Enter avanza» además pasa al campo siguiente: avanzaba
    // e intentaba guardar. En un diálogo marcado con data-enter-solo-avanza se descarta ese clic y nada más: Enter sigue llegando a
    // Blazor, a Syncfusion y a «Enter avanza», que en el último campo lleva al botón principal; ahí otro Enter lo pulsa (un clic real).
    // Con «Enter avanza» apagado por el usuario, el diálogo guarda con Enter como siempre. En un campo de varias líneas el SfDialog pulsa
    // el botón con Ctrl+Enter: también se descarta (revisión del #505, el motivo del estado de un producto).
    let clicDelDialogo = null;
    function alPulsarEnterEnDialogoMarcado(e) {
        clicDelDialogo = null;
        if (e.key !== 'Enter' || e.isComposing || e.altKey || e.metaKey || !estado.enterAvanza) return;
        const el = e.target;
        if (!(el instanceof Element)) return;
        const pulsaria = e.ctrlKey ? el.tagName === 'TEXTAREA' || el.isContentEditable : el.tagName === 'INPUT';
        if (!pulsaria) return;
        const dialogo = el.closest('.e-dialog');
        if (dialogo && el.closest('[data-enter-solo-avanza]')) clicDelDialogo = { dialogo, hasta: performance.now() + 1000 };
    }
    function alClicSinteticoDelDialogo(e) {
        const c = clicDelDialogo;
        if (!c || e.isTrusted || performance.now() > c.hasta) return;
        const boton = e.target instanceof Element ? e.target.closest('.e-footer-content button.e-primary') : null;
        if (!boton || !c.dialogo.contains(boton)) return;
        // Con Ctrl+Enter en un campo de varias líneas el SfDialog pulsa dos veces: se descartan todos sus clics de ese Enter.
        e.preventDefault();
        e.stopImmediatePropagation();
    }
    window.addEventListener('keydown', alPulsarEnterEnDialogoMarcado, true);
    window.addEventListener('click', alClicSinteticoDelDialogo, true);

    // ------------------------------------------------------------------------------------- Enter sin rebote --
    // 036 (T446): en el cobro, Enter lleva el cursor al paso siguiente y otro Enter lo ejecuta: del valor a los medios (registra el pago) y de
    // ahí a «Confirmar» (cierra la venta). Dos Enter casi juntos, o uno sostenido, hacían el paso siguiente sin que nadie lo quisiera. En un elemento
    // con data-sin-rebote no cuenta un Enter repetido ni el que llega antes de REBOTE_MS de haber recibido el cursor; el siguiente sí.
    // La hora es la de la tecla (timeStamp), no la de cuando se atiende: con el equipo ocupado, un rebote sigue siendo un rebote.
    const REBOTE_MS = 200;
    function descartarRebote(e) {
        if (e.key !== 'Enter' || e.isComposing) return;
        const el = e.target instanceof Element ? e.target.closest('[data-sin-rebote]') : null;
        if (!el || (!e.repeat && e.timeStamp - (tomadoEn.get(e.target) ?? -Infinity) >= REBOTE_MS)) return;
        e.preventDefault();
        e.stopImmediatePropagation();
    }
    window.addEventListener('keydown', descartarRebote, true);

    // 2026-11-23: Tab en el último campo de una línea (data-linea) va a donde va Enter (data-siguiente: el campo de producto).
    function alPulsarTabEnLinea(e) {
        if (e.key !== 'Tab' || e.shiftKey || e.altKey || e.ctrlKey || e.metaKey || e.defaultPrevented) return;
        const el = e.target;
        if (!(el instanceof Element) || !esCampo(el)) return;
        const zona = el.closest('[data-zona-teclado][data-linea]');
        if (!zona || !zona.getAttribute('data-siguiente')) return;
        const campos = camposDe(zona);
        if (campos.length === 0 || campos[campos.length - 1] !== el) return;
        const destino = destinoAlTerminar(zona);
        if (destino && enfocarElemento(destino)) e.preventDefault();
    }
    window.addEventListener('keydown', alPulsarTabEnLinea, true);

    window.addEventListener('pointerdown', function (e) { porTeclado = false; abajoEn = e.target; }, true);

    // 036 (hallazgo de la etapa 1): un campo de valor queda seleccionado también al entrar con clic. Lo seleccionado al tomar el
    // cursor el navegador lo deshace al soltar el botón; por eso se selecciona después de soltarlo, y sólo si la persona no arrastró
    // para escoger una parte. Es mouseup y no pointerup: con el dedo, pointerup llega antes de que el campo tome el cursor.
    let abajoEn = null;
    let valorPorClic = null;
    // Con el equipo ocupado las teclas llegan antes que la selección diferida: si ya se escribió, seleccionar haría que la tecla
    // siguiente borrara lo anterior («1.500» quedaba en «500»).
    let escritoEn = null;
    window.addEventListener('input', function (e) { escritoEn = e.target; }, true);

    window.addEventListener('focusin', function (e) {
        const el = e.target;
        valorPorClic = !porTeclado && el === abajoEn && el instanceof HTMLInputElement && el.hasAttribute('data-valor')
            && !el.readOnly && !el.hasAttribute('data-sin-seleccion') ? el : null;
    }, true);
    window.addEventListener('mouseup', function () {
        const el = valorPorClic;
        valorPorClic = null;
        if (!el || document.activeElement !== el || el.selectionStart !== el.selectionEnd) return;
        setTimeout(function () {
            if (document.activeElement === el && escritoEn !== el && el.selectionStart === el.selectionEnd) { try { el.select(); } catch (err) { /* nada */ } }
        }, 0);
    }, true);

    window.addEventListener('focusin', function (e) {
        const el = e.target;
        tomadoEn.set(el, performance.now());
        escritoEn = null;
        if (globoDe && el !== globoDe) cerrarAyuda();
        if (!porTeclado || !(el instanceof HTMLInputElement)) return;
        if (!TIPOS_DE_TEXTO.has((el.type || '').toLowerCase()) || el.readOnly || el.hasAttribute('data-sin-seleccion')) return;
        setTimeout(function () { if (document.activeElement === el && escritoEn !== el) { try { el.select(); } catch (err) { /* nada */ } } }, 0);
    }, true);

    window.addEventListener('focusout', alPerderElCursor, true);

    window.addEventListener('scroll', function () { cerrarAyuda(); }, true);

    // ---------------------------------------------------------------------------------- API para el .NET --

    function leerPreferenciaGuardada() {
        try {
            const p = JSON.parse(window.localStorage.getItem('erp-preferencias') || '{}');
            const v = p.enterAvanza ?? p['ui.enter-avanza'];
            if (v === false || v === 'no') estado.enterAvanza = false;
        } catch (err) { /* sin almacenamiento: queda encendido */ }
    }
    leerPreferenciaGuardada();

    window.ingeniaTeclado = {
        /** Aplica la preferencia del usuario (Q3): { enterAvanza: true|false }. */
        configurar(opciones) {
            if (opciones && typeof opciones.enterAvanza === 'boolean') estado.enterAvanza = opciones.enterAvanza;
        },

        /** Registra las teclas de una pantalla o componente; el último registro decide primero. Devuelve el identificador. */
        registrar(dotnet, teclas) {
            const id = siguienteId++;
            pila.push({ id, dotnet, teclas: new Set((teclas || []).filter(Boolean)) });
            return id;
        },

        /** Suelta un registro. */
        soltar(id) {
            const i = pila.findIndex(r => r.id === id);
            if (i >= 0) pila.splice(i, 1);
        },

        /** Enfoca un elemento (selector CSS o referencia) y selecciona su texto. */
        enfocar(objetivo) {
            const el = typeof objetivo === 'string' ? document.querySelector(objetivo) : objetivo;
            return enfocarElemento(el);
        },

        /** Enfoca el primer campo de una zona (selector CSS o referencia). */
        enfocarPrimero(objetivo) {
            const zona = typeof objetivo === 'string' ? document.querySelector(objetivo) : objetivo;
            if (!zona) return false;
            return enfocarElemento(camposDe(zona)[0]);
        },

        /**
         * 2026-11-16: enfoca el primer campo que sigue a un elemento (selector o referencia) en su zona, sin contar los de adentro. Lo usa
         * la grilla de comprobantes después de elegir una cuenta o un tercero: el buscador se vuelve una etiqueta y el foco no tiene dónde
         * quedar. Sin campo después, va adonde iría Enter al terminar la zona.
         */
        enfocarDespuesDe(objetivo) {
            const el = typeof objetivo === 'string' ? document.querySelector(objetivo) : objetivo;
            if (!el) return false;
            const zona = zonaDe(el);
            const siguiente = camposDe(zona).find(c => !el.contains(c) && (el.compareDocumentPosition(c) & Node.DOCUMENT_POSITION_FOLLOWING));
            if (siguiente) return enfocarElemento(siguiente);
            const destino = destinoAlTerminar(zona);
            return destino ? enfocarElemento(destino) : false;
        },

        /** 2026-11-16: F2 sobre una lista desplegable: la enfoca y abre sus opciones (showPicker donde el navegador lo tenga). */
        desplegar(objetivo) {
            const el = typeof objetivo === 'string' ? document.querySelector(objetivo) : objetivo;
            if (!el || el.disabled) return false;
            // 036 (T436): la lista del kit se abre como con el ratón; no es un select y no tiene showPicker.
            const lista = el.closest('.kit-campo .e-ddl');
            if (lista) { if (!esCampo(lista)) return false; lista.focus(); if (!listaDelKitAbierta(lista)) lista.click(); return true; }
            el.focus();
            try { if (typeof el.showPicker === 'function') el.showPicker(); } catch (err) { /* sin gesto del usuario algunos navegadores no la abren */ }
            return document.activeElement === el;
        },

        /**
         * 2026-12-21 (pedido del dueño): la lista de un buscador, flotando sobre la pantalla (capa superior del navegador): ni la grilla ni un diálogo la
         * recortan. Ocho opciones a la vista; si debajo no caben cinco y arriba hay más sitio, abre hacia arriba. Más ancha que la celda para leer el código y
         * el nombre. Se llama cada vez que la lista se dibuja. Sin popover (navegador viejo) queda donde la pone la hoja de estilos.
         */
        flotar(objetivo) {
            const lista = typeof objetivo === 'string' ? document.querySelector(objetivo) : objetivo;
            if (!lista || typeof lista.showPopover !== 'function') return false;
            const campo = lista.closest('.buscador-de-cuenta, .person-search-picker');
            const ancla = campo && campo.querySelector('input');
            if (!ancla) return false;
            const poner = () => {
                const r = ancla.getBoundingClientRect();
                const primera = lista.querySelector('li');
                const fila = (primera && primera.offsetHeight) || 28;
                const abajo = window.innerHeight - r.bottom - 8, arriba = r.top - 8;
                const haciaArriba = abajo < Math.min(fila * 5 + 10, lista.scrollHeight) && arriba > abajo;
                const ancho = Math.min(Math.max(r.width, 460), window.innerWidth - 16);
                const e = lista.style;
                e.width = ancho + 'px';
                e.left = Math.max(8, Math.min(r.left, window.innerWidth - ancho - 8)) + 'px';
                e.maxHeight = Math.min(fila * 8 + 10, haciaArriba ? arriba : abajo) + 'px';
                e.top = haciaArriba ? 'auto' : (r.bottom + 2) + 'px';
                e.bottom = haciaArriba ? (window.innerHeight - r.top + 2) + 'px' : 'auto';
            };
            if (!lista.hasAttribute('popover')) {
                lista.setAttribute('popover', 'manual');
                lista.classList.add('lista-flotante');
                lista.showPopover();
                const seguir = (e) => {
                    if (!lista.isConnected) {
                        window.removeEventListener('scroll', seguir, true);
                        window.removeEventListener('resize', seguir);
                    } else if (e.target !== lista) poner();
                };
                window.addEventListener('scroll', seguir, true);
                window.addEventListener('resize', seguir);
            }
            poner();
            return true;
        },

        /** Lleva a la vista la opción marcada (aria-selected="true") de una lista. */
        mostrarMarcado(lista) {
            const contenedor = typeof lista === 'string' ? document.querySelector(lista) : lista;
            const marcado = contenedor && contenedor.querySelector('[aria-selected="true"]');
            if (marcado) marcado.scrollIntoView({ block: 'nearest' });
        },

        /** Deja a la vista lo último de una zona que crece (la conversación del asistente). */
        bajarAlFinal(zona) {
            if (zona) zona.scrollTop = zona.scrollHeight;
        },

        /**
         * 2026-12-22 (pedido del dueño): al pasar a una línea del comprobante, su fila de saldos (la que va debajo) queda a la vista: se desplaza
         * sólo la caja de las líneas y sólo lo que falte; en la última línea, hasta el final. Si después la línea crece (al elegir el tercero ocupa
         * dos renglones), la sigue, salvo que quien digita ya se haya desplazado a otra parte.
         */
        mostrarSaldos(fila) {
            if (saldosSeguidos) { saldosSeguidos.disconnect(); saldosSeguidos = null; }
            const linea = fila && fila.previousElementSibling;
            if (!linea) return false;
            const alto = () => linea.offsetHeight + fila.offsetHeight;
            let antes = alto();
            bajarHasta(fila, linea, Infinity);
            if (typeof ResizeObserver === 'function') {
                saldosSeguidos = new ResizeObserver(() => {
                    if (!fila.isConnected) { if (saldosSeguidos) { saldosSeguidos.disconnect(); saldosSeguidos = null; } return; }
                    const ahora = alto(), crecio = ahora - antes;
                    antes = ahora;
                    if (crecio > 0) bajarHasta(fila, linea, crecio + 1);
                });
                saldosSeguidos.observe(linea);
                saldosSeguidos.observe(fila);
            }
            return true;
        },

        /** Cierra la ayuda de campo si está abierta. */
        cerrarAyuda,

        /** Una comodidad del equipo en localStorage (datáfono, últimas elecciones); nunca datos personales. Falla en silencio. */
        recordar(clave, valor) {
            try {
                if (valor === null || valor === undefined || valor === '') window.localStorage.removeItem(clave);
                else window.localStorage.setItem(clave, String(valor));
                return true;
            } catch (err) { return false; }
        },

        recordado(clave) {
            try { return window.localStorage.getItem(clave); } catch (err) { return null; }
        },
    };
})();
