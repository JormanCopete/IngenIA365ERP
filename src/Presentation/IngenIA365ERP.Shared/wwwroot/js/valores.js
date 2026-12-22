// 036 (2026-12-15). Mientras un campo de valor tenga escrito algo que no se entiende («50.000» en pesos), la pantalla no cobra, no
// guarda ni reparte: dice por qué junto al campo y deja el cursor en él.
//
// Un campo que no entiende lo escrito conserva el valor que tenía. Sin esto, la acción seguía con ese valor: la caja cobraba la cuota
// completa a quien entregaba 50.000. CampoDeValor deja el motivo en data-sin-entender; aquí se mira esa marca antes de que la
// tecla o el clic le lleguen a nadie.
//
// Está en un solo sitio porque toda acción de una persona llega como una tecla o como un clic. Escucha en window, en captura, y se carga
// ANTES que pos.js y teclado.js: los atajos de una pantalla, las teclas del punto de venta, los manejadores de Blazor y los botones de
// Syncfusion reciben el evento después, o no lo reciben. Un campo de valor nuevo queda cubierto sin escribir nada en su pantalla.
//
// - Lo escrito se lee antes de decidir: con el cursor en el campo, F10 o Enter no pasan por «change», y la acción usaba el valor anterior
//   aunque lo escrito estuviera bien.
// - Cuenta lo que está a la vista: los campos del diálogo de encima o, si no hay, los de la página.
// - Siempre se puede salir: Esc, Tab, los enlaces, la X del diálogo y los botones Cancelar, Cerrar, No, Volver y Quitar (o la papelera).
//   Borrar lo escrito también sirve: vacío se entiende.
// - En la app MAUI la pantalla contesta un momento después (en el navegador, enseguida): la tecla o el clic esperan esa respuesta y
//   se repiten. CampoDeValor cuenta sus lecturas en data-lecturas.
(function () {
    const CAMPO = 'input[data-valor]';
    const SIN_ENTENDER = 'input[data-sin-entender]';
    const PULSABLES = 'button, a.e-btn, [role="button"], [role="tab"], .e-tab-header .e-toolbar-item, input[type="submit"], input[type="button"]';
    const EDITABLES = 'input, select, textarea, [contenteditable="true"]';
    const SALIDAS = /^(cancelar|cerrar|no|volver|quitar)$/i;
    const TECLAS_DE_SALIDA = new Set(['Ctrl+Delete', 'Ctrl+Alt+X']);
    const ESPERA_MS = 1500;

    const sinLeer = new WeakSet();
    let lectura = null;
    let repitiendo = false;
    let aviso = null;
    let avisado = null;

    function visible(el) {
        return el.isConnected && el.getClientRects().length > 0 && getComputedStyle(el).visibility !== 'hidden';
    }

    // ------------------------------------------------------------------------------------- leer lo escrito --

    window.addEventListener('input', function (e) {
        if (!(e.target instanceof Element) || !e.target.matches(CAMPO)) return;
        sinLeer.add(e.target);
        if (e.target === avisado) cerrarAviso();
    }, true);

    window.addEventListener('change', function (e) {
        if (!(e.target instanceof Element) || !e.target.matches(CAMPO)) return;
        sinLeer.delete(e.target);
        lectura = { campo: e.target, antes: e.target.getAttribute('data-lecturas'), hasta: performance.now() + ESPERA_MS };
    }, true);

    function leerLoEscrito() {
        const el = document.activeElement;
        if (el && sinLeer.has(el)) el.dispatchEvent(new Event('change', { bubbles: true }));
    }

    /** Si la pantalla todavía no contesta lo último que se escribió. */
    function leyendo() {
        if (!lectura) return false;
        const { campo, antes, hasta } = lectura;
        if (campo.isConnected && campo.getAttribute('data-lecturas') === antes && performance.now() < hasta) return true;
        lectura = null;
        return false;
    }

    function alTerminarDeLeer(seguir) {
        if (leyendo()) setTimeout(function () { alTerminarDeLeer(seguir); }, 15);
        else seguir();
    }

    // --------------------------------------------------------------------------------- el campo por corregir --

    function porCorregir() {
        const dialogo = Array.from(document.querySelectorAll('.e-dialog.e-popup-open')).filter(visible).pop();
        return Array.from((dialogo || document).querySelectorAll(SIN_ENTENDER)).find(function (c) { return !c.disabled && !c.readOnly && visible(c); }) || null;
    }

    function detener(e) {
        e.preventDefault();
        e.stopImmediatePropagation();
    }

    function avisar(campo) {
        campo.focus();
        campo.select();
        if (!aviso) {
            aviso = document.createElement('div');
            aviso.className = 'ayuda-de-campo aviso-de-valor';
            aviso.setAttribute('role', 'alert');
        }
        const titulo = document.createElement('div');
        titulo.className = 'ayuda-de-campo-titulo';
        titulo.textContent = 'No se hizo nada: corrija primero este valor.';
        const motivo = document.createElement('div');
        motivo.textContent = campo.getAttribute('data-sin-entender');
        aviso.replaceChildren(titulo, motivo);
        document.body.appendChild(aviso);
        avisado = campo;
        colocar();
    }

    /** Encima del campo: debajo ya está el motivo. */
    function colocar() {
        if (!avisado) return;
        const r = avisado.getBoundingClientRect();
        const arriba = r.top - aviso.offsetHeight - 6;
        aviso.style.left = (Math.max(8, Math.min(r.left, window.innerWidth - aviso.offsetWidth - 8)) + window.scrollX) + 'px';
        aviso.style.top = ((arriba > 8 ? arriba : r.bottom + 6) + window.scrollY) + 'px';
    }

    function cerrarAviso() {
        if (aviso) aviso.remove();
        avisado = null;
    }

    window.addEventListener('focusout', function (e) { if (e.target === avisado) cerrarAviso(); }, true);
    window.addEventListener('scroll', colocar, true);

    // --------------------------------------------------------------------------------------------- teclas --

    function nombreDe(e) {
        return (e.ctrlKey ? 'Ctrl+' : '') + (e.altKey ? 'Alt+' : '') + (e.key.length === 1 ? e.key.toUpperCase() : e.key);
    }

    /** Si la tecla puede hacer algo más que escribir o moverse. */
    function esAccion(e) {
        if (!e.key || e.isComposing || TECLAS_DE_SALIDA.has(nombreDe(e))) return false;
        if (/^F\d{1,2}$/.test(e.key)) return e.key !== 'F5' && e.key !== 'F12';
        const el = e.target instanceof Element ? e.target : null;
        const escribe = !!el && !!el.closest(EDITABLES);
        if (e.key === 'Enter') return !(el && (el.tagName === 'TEXTAREA' || el.closest('a[href]') || esSalida(el.closest(PULSABLES))));
        // Copiar, pegar y deshacer en un campo no son acciones de la pantalla; AltGr (Ctrl+Alt) escribe la arroba.
        if (e.altKey && !e.ctrlKey) return /^\d$/.test(e.key);
        if (e.ctrlKey || e.metaKey) return e.ctrlKey && e.altKey ? /^[a-z]$/i.test(e.key) : /^[sd]$/i.test(e.key);
        // Fuera de un campo, una letra o un número es la tecla de un medio de pago.
        return !escribe && e.key.length === 1 && e.key !== ' ';
    }

    function repetirTecla(e) {
        const copia = new KeyboardEvent('keydown', {
            key: e.key, code: e.code, bubbles: true, cancelable: true, ctrlKey: e.ctrlKey, altKey: e.altKey, shiftKey: e.shiftKey, metaKey: e.metaKey, repeat: e.repeat,
        });
        Object.defineProperty(copia, 'keyCode', { get: function () { return e.keyCode; } });
        const destino = e.target instanceof Node && e.target.isConnected ? e.target : document.body;
        repitiendo = true;
        try { destino.dispatchEvent(copia); } finally { repitiendo = false; }
    }

    window.addEventListener('keydown', function (e) {
        if (repitiendo || !esAccion(e)) return;
        leerLoEscrito();
        if (leyendo()) {
            detener(e);
            alTerminarDeLeer(function () {
                const campo = porCorregir();
                if (campo) avisar(campo); else repetirTecla(e);
            });
            return;
        }
        const campo = porCorregir();
        if (!campo) return;
        detener(e);
        avisar(campo);
    }, true);

    // ---------------------------------------------------------------------------------------------- clics --

    function esSalida(boton) {
        if (!boton) return false;
        if (boton.matches('.e-dlg-closeicon-btn') || boton.querySelector('.e-trash, .e-arrow-left')) return true;
        return SALIDAS.test(boton.textContent.replace(/\(.*?\)/g, '').trim());
    }

    /** Un botón de la misma página o del mismo diálogo que el campo: el menú, la barra de arriba y los avisos no son de la pantalla. */
    function esDeLaPantalla(boton, campo) {
        const zona = campo.closest('.e-dialog') || campo.closest('.erp-content, .pos-layout') || document.body;
        return zona.contains(boton);
    }

    window.addEventListener('click', function (e) {
        if (repitiendo) return;
        const boton = e.target instanceof Element ? e.target.closest(PULSABLES) : null;
        if (!boton || esSalida(boton)) return;
        leerLoEscrito();
        if (leyendo()) {
            detener(e);
            alTerminarDeLeer(function () {
                const campo = porCorregir();
                if (campo && esDeLaPantalla(boton, campo)) { avisar(campo); return; }
                repitiendo = true;
                try { if (boton.isConnected) boton.click(); } finally { repitiendo = false; }
            });
            return;
        }
        const campo = porCorregir();
        if (!campo || !esDeLaPantalla(boton, campo)) return;
        detener(e);
        avisar(campo);
    }, true);

    // ------------------------------------------------------------------------------------ campos enteros --

    // Los campos numéricos de Syncfusion que quedan son enteros (días, meses, consecutivos: LosDecimalesNoUsanElCampoNumericoDeSyncfusion).
    // Con el punto como decimal, «1.500» no cabía en un entero y el componente lo cambiaba por 2147483647. Aquí el separador no se
    // escribe: «1.500» queda 1500. Lo pegado entra sin sus separadores de miles; con decimales no entra.
    const ENTERO = 'input.e-numerictextbox';

    function enUnEntero(e) {
        return e.target instanceof Element && e.target.matches(ENTERO);
    }

    /** Lo que llega de una vez (pegado, o del teclado de un celular, que no dice la tecla). */
    function sinSeparadores(e, texto) {
        if (!texto || !/[.,]/.test(texto)) return;
        detener(e);
        if (/^\s*-?\d{1,3}([.,]\d{3})+\s*$/.test(texto)) document.execCommand('insertText', false, texto.replace(/[^\d-]/g, ''));
    }

    window.addEventListener('keydown', function (e) {
        if (enUnEntero(e) && !e.ctrlKey && !e.altKey && !e.metaKey && /^([.,]|Decimal|Separator)$/.test(e.key)) detener(e);
    }, true);

    window.addEventListener('beforeinput', function (e) { if (enUnEntero(e)) sinSeparadores(e, e.data); }, true);

    window.addEventListener('paste', function (e) { if (enUnEntero(e) && e.clipboardData) sinSeparadores(e, e.clipboardData.getData('text')); }, true);
})();
