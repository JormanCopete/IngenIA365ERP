/* =============================================================================
   Ventanas independientes, como en una aplicación de escritorio (2026-11-17).

   «Abrir en ventana nueva» abre una opción en una ventana propia —sin pestañas ni
   barra de direcciones; en la app instalada, una ventana de la app— que puede
   moverse a otro monitor. Tres formas de pedirlo:

   - el botón que aparece al pasar el ratón por una opción del menú;
   - Ctrl+clic, Mayús+clic o clic con la rueda sobre cualquier enlace de la app;
   - el botón de la barra superior, que abre la pantalla actual.

   La sesión: si la cooperativa lo permite (Security.Session.NewWindowInheritsSession),
   la ventana nueva la hereda de la que la abrió —sin volver a entrar— y las dos
   quedan en el mismo grupo (inactividad común; cerrar sesión cierra todas). La
   ventana se abre SIEMPRE con noopener (2026-12-01: con opener las dos corrían en
   el mismo hilo y una congelaba a la otra). La URL lleva ?erp-ventana=…:

     s.{ficha}   tomar la sesión del traspaso ingenia365-traspaso:{ficha} (localStorage,
                 un solo uso, 30 s);
     n.{ficha}   empezar sin sesión.

   Lo recoge un guion en la cabeza de App.razor ANTES de que arranque Blazor, que
   borra el traspaso y quita la marca de la URL, así un F5 no vuelve a copiar nada.
   MAUI no carga este archivo: allí no hay ventanas.
   ========================================================================== */

window.erpVentanas = (function () {
    let heredar = true;
    let consecutivo = 0;
    let boton = null;
    let enlaceActual = null;
    let ocultarEn = 0;

    function configurar(valor) {
        heredar = !!valor;
    }

    /* Abre la ruta (relativa al sitio) en una ventana nueva. false si el navegador
       la bloqueó. La ventana sale escalonada para que no tape exacto a la anterior. */
    function abrir(ruta) {
        let url;
        try {
            url = new URL(ruta, location.href);
        } catch (e) {
            return false;
        }
        if (url.origin !== location.origin) return false;

        const ancho = Math.max(800, Math.round((window.outerWidth || screen.availWidth) * 0.85));
        const alto = Math.max(600, Math.round((window.outerHeight || screen.availHeight) * 0.85));
        const paso = 32 * ((consecutivo % 6) + 1);
        const izquierda = Math.max(0, (window.screenX || 0) + paso);
        const arriba = Math.max(0, (window.screenY || 0) + paso);
        consecutivo++;

        /* 2026-12-01: SIEMPRE con noopener. Una ventana del mismo origen que conserva window.opener queda en el mismo
           grupo de navegación que la que la abrió y el navegador las corre en el MISMO hilo: mientras la nueva arrancaba
           Blazor WebAssembly o pintaba una pantalla pesada (el estado de cuenta), la caja se congelaba. Sin opener, la
           sesión viaja por un traspaso de un solo uso en localStorage que el guion de App.razor recoge y borra. */
        const ficha = (window.crypto && crypto.randomUUID ? crypto.randomUUID() : Date.now() + '-' + Math.random().toString(36).slice(2))
            + '-' + consecutivo;
        if (heredar && !dejarTraspaso(ficha)) return abrirSinSesion(url, ancho, alto, izquierda, arriba);
        url.searchParams.set(MARCA, (heredar ? 's.' : 'n.') + ficha);
        window.open(url.pathname + url.search + url.hash, '_blank', rasgos(ancho, alto, izquierda, arriba));
        // Con noopener el navegador devuelve null aunque la abra: no se sabe si la bloqueó (lo avisa su propio ícono).
        return true;
    }

    const MARCA = 'erp-ventana';
    const PREFIJO = 'ingenia365:';
    const TRASPASO = 'ingenia365-traspaso:';
    const VIGENCIA_TRASPASO_MS = 30000;

    function rasgos(ancho, alto, izquierda, arriba) {
        return 'popup=yes,noopener,width=' + ancho + ',height=' + alto + ',left=' + izquierda + ',top=' + arriba;
    }

    function abrirSinSesion(url, ancho, alto, izquierda, arriba) {
        url.searchParams.set(MARCA, 'n.0');
        window.open(url.pathname + url.search + url.hash, '_blank', rasgos(ancho, alto, izquierda, arriba));
        return true;
    }

    /* Deja las claves de la app del sessionStorage para que las tome la ventana nueva, una sola vez y por 30 s. Si sigue
       ahí al vencer, se borra. false si no hay almacenamiento: la ventana nueva pide entrar, como antes sin acceso. */
    function dejarTraspaso(ficha) {
        try {
            const datos = {};
            for (let i = 0; i < sessionStorage.length; i++) {
                const k = sessionStorage.key(i);
                if (k && k.indexOf(PREFIJO) === 0) datos[k] = sessionStorage.getItem(k);
            }
            localStorage.setItem(TRASPASO + ficha, JSON.stringify({ expira: Date.now() + VIGENCIA_TRASPASO_MS, datos: datos }));
            setTimeout(function () {
                try { localStorage.removeItem(TRASPASO + ficha); } catch (e) { /* nada que limpiar */ }
            }, VIGENCIA_TRASPASO_MS);
            return true;
        } catch (e) {
            return false;
        }
    }

    /* ---------- Enlaces de la app ---------- */

    function enlaceInterno(el) {
        const a = el && el.closest ? el.closest('a[href]') : null;
        if (!a) return null;
        if (a.hasAttribute('download') || (a.target && a.target !== '_self')) return null;
        const href = a.getAttribute('href');
        if (!href || href.startsWith('#') || href.startsWith('javascript:') || href.startsWith('mailto:')
            || href.startsWith('tel:')) return null;
        let url;
        try { url = new URL(a.href, location.href); } catch (e) { return null; }
        if (url.origin !== location.origin || url.pathname.startsWith('/api/') || url.pathname.startsWith('/_')) return null;
        return a;
    }

    // Ctrl/Mayús/Cmd+clic: lo que en el navegador abriría una pestaña sin sesión abre una ventana de la app con ella.
    document.addEventListener('click', function (e) {
        if (e.button !== 0 || !(e.ctrlKey || e.shiftKey || e.metaKey) || e.altKey) return;
        const a = enlaceInterno(e.target);
        if (!a) return;
        e.preventDefault();
        e.stopPropagation();
        abrir(a.href);
    }, true);

    // Clic con la rueda.
    document.addEventListener('auxclick', function (e) {
        if (e.button !== 1) return;
        const a = enlaceInterno(e.target);
        if (!a) return;
        e.preventDefault();
        e.stopPropagation();
        abrir(a.href);
    }, true);

    /* ---------- El botón sobre las opciones del menú ----------
       Uno solo, flotante y fuera del árbol de Blazor (meterlo dentro de cada enlace
       le cambiaría el DOM al menú que Blazor administra). */

    function crearBoton() {
        boton = document.createElement('button');
        boton.type = 'button';
        boton.className = 'erp-abrir-ventana';
        boton.title = 'Abrir en ventana nueva (también Ctrl+clic)';
        boton.setAttribute('aria-label', 'Abrir en ventana nueva');
        boton.innerHTML = '<span class="e-icons e-open-link" aria-hidden="true"></span>';
        boton.addEventListener('mousedown', function (e) { e.preventDefault(); });
        boton.addEventListener('click', function (e) {
            e.preventDefault();
            e.stopPropagation();
            if (enlaceActual) abrir(enlaceActual.href);
            ocultar();
        });
        boton.addEventListener('mouseenter', function () { clearTimeout(ocultarEn); });
        boton.addEventListener('mouseleave', programarOcultar);
        document.body.appendChild(boton);
    }

    function mostrar(a) {
        if (!boton) crearBoton();
        clearTimeout(ocultarEn);
        enlaceActual = a;
        const r = a.getBoundingClientRect();
        const lado = Math.min(28, Math.max(20, r.height - 6));
        boton.style.width = lado + 'px';
        boton.style.height = lado + 'px';
        boton.style.top = Math.round(r.top + (r.height - lado) / 2) + 'px';
        boton.style.left = Math.round(r.right - lado - 4) + 'px';
        boton.classList.add('visible');
        vigilar();
    }

    function ocultar() {
        if (boton) boton.classList.remove('visible');
        enlaceActual = null;
        clearInterval(vigilancia);
        vigilancia = 0;
    }

    /* 2026-11-23: el botón quedaba «huérfano» sobre la pantalla. Una opción que se quita del
       DOM (menú contraído, grupo cerrado, página nueva) no dispara mouseout, así que el botón
       seguía pintado donde estaba. Mientras está visible se comprueba que la opción siga en
       la página, visible y en el mismo sitio; si no, se esconde. */
    let vigilancia = 0;

    function sigueSobreLaOpcion() {
        if (!enlaceActual || !enlaceActual.isConnected) return false;
        const r = enlaceActual.getBoundingClientRect();
        if (r.width === 0 || r.height === 0) return false;
        const lado = parseFloat(boton.style.width) || 0;
        return Math.abs(Math.round(r.right - lado - 4) - parseFloat(boton.style.left)) < 2
            && Math.abs(Math.round(r.top + (r.height - lado) / 2) - parseFloat(boton.style.top)) < 2;
    }

    function vigilar() {
        if (vigilancia) return;
        vigilancia = setInterval(function () {
            if (!sigueSobreLaOpcion()) ocultar();
        }, 250);
    }

    function programarOcultar() {
        clearTimeout(ocultarEn);
        ocultarEn = setTimeout(ocultar, 150);
    }

    document.addEventListener('mouseover', function (e) {
        const a = e.target && e.target.closest ? e.target.closest('.nav-menu a[href]') : null;
        if (a && enlaceInterno(a)) mostrar(a);
    });
    document.addEventListener('mouseout', function (e) {
        const a = e.target && e.target.closest ? e.target.closest('.nav-menu a[href]') : null;
        if (a && (!e.relatedTarget || (e.relatedTarget !== boton && !(boton && boton.contains(e.relatedTarget))))) programarOcultar();
    });
    // El menú se desplaza: el botón no puede quedarse flotando en otra opción.
    document.addEventListener('scroll', ocultar, true);
    // Un clic en la opción (o en cualquier otra parte) navega o cambia el menú: el botón sobra.
    document.addEventListener('click', function (e) {
        if (boton && !boton.contains(e.target)) ocultar();
    }, true);
    // Respaldo: el ratón ya no está ni sobre la opción ni sobre el botón.
    document.addEventListener('mousemove', function (e) {
        if (!enlaceActual || !boton) return;
        if (!enlaceActual.contains(e.target) && !boton.contains(e.target)) programarOcultar();
    }, { passive: true });
    window.addEventListener('resize', ocultar);
    window.addEventListener('blur', ocultar);

    return { configurar, abrir, disponible: function () { return true; } };
})();
