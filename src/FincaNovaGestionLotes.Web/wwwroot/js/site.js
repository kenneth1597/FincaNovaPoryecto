// Menú del celular. Cerrado queda oculto para el teclado (visibility en el CSS);
// abierto, el resto de la página se bloquea y el foco entra al menú.
(function () {
    var boton = document.getElementById('fnMenuButton');
    var cerrar = document.getElementById('fnMenuCerrar');
    var fondo = document.getElementById('fnBackdrop');
    if (!boton || !cerrar || !fondo) return;
    var resto = document.querySelectorAll('.fn-main, .fn-skip');
    var movil = window.matchMedia('(max-width: 991px)');

    function abrir(abierto) {
        if (abierto === document.body.classList.contains('fn-sidebar-open')) return;
        document.body.classList.toggle('fn-sidebar-open', abierto);
        boton.setAttribute('aria-expanded', abierto ? 'true' : 'false');
        resto.forEach(function (el) { el.inert = abierto; });
        (abierto ? cerrar : boton).focus();
    }

    // En el celular el nombre del módulo es solo un título: sus páginas van debajo.
    function ajustar() {
        if (!movil.matches) abrir(false);
        document.querySelectorAll('.fn-rail-link').forEach(function (a) {
            if (movil.matches) a.setAttribute('tabindex', '-1'); else a.removeAttribute('tabindex');
        });
    }

    boton.addEventListener('click', function () { abrir(true); });
    cerrar.addEventListener('click', function () { abrir(false); });
    fondo.addEventListener('click', function () { abrir(false); });
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') abrir(false);
    });
    movil.addEventListener('change', ajustar);
    ajustar();
})();

// Pestañas del módulo: deja a la vista la pestaña activa y difumina el borde
// donde todavía hay más pestañas.
(function () {
    var tabs = document.querySelector('.fn-tabs');
    if (!tabs) return;
    var activa = tabs.querySelector('.active');

    function bordes() {
        tabs.classList.toggle('hay-antes', tabs.scrollLeft > 4);
        tabs.classList.toggle('hay-mas', tabs.scrollLeft + tabs.clientWidth < tabs.scrollWidth - 4);
    }
    if (activa) {
        tabs.scrollLeft += activa.getBoundingClientRect().left - tabs.getBoundingClientRect().left
            - (tabs.clientWidth - activa.offsetWidth) / 2;
    }
    tabs.addEventListener('scroll', bordes, { passive: true });
    window.addEventListener('resize', bordes);
    bordes();
})();

// Tablas más anchas que la pantalla: se pueden desplazar con las flechas del teclado.
(function () {
    var tablas = document.querySelectorAll('.fn-v2-table-wrap');
    if (!tablas.length || !window.ResizeObserver) return;

    function revisar(caja) {
        if (caja.scrollWidth > caja.clientWidth + 1) {
            var seccion = caja.closest('section');
            var titulo = seccion && seccion.querySelector('h2, h3');
            if (titulo) {
                titulo = titulo.cloneNode(true);
                titulo.querySelectorAll('[aria-hidden="true"]').forEach(function (x) { x.remove(); });
            }
            caja.tabIndex = 0;
            caja.setAttribute('role', 'region');
            caja.setAttribute('aria-label', 'Tabla: ' + (titulo ? titulo.textContent.replace(/\s+/g, ' ').trim() : 'datos'));
        } else {
            ['tabindex', 'role', 'aria-label'].forEach(function (a) { caja.removeAttribute(a); });
        }
    }
    var observador = new ResizeObserver(function (cambios) {
        cambios.forEach(function (c) { revisar(c.target); });
    });
    tablas.forEach(function (caja) { observador.observe(caja); });
})();

// "Volver a la página anterior" (páginas de error): solo aparece si hay una página anterior.
document.querySelectorAll('[data-volver]').forEach(function (boton) {
    if (history.length < 2) return;
    boton.hidden = false;
    boton.addEventListener('click', function () { history.back(); });
});

// Foco inicial solo con mouse: en el celular abriría el teclado al entrar.
(function () {
    var campo = document.querySelector('[data-autofocus]');
    if (campo && window.matchMedia('(hover: hover) and (pointer: fine)').matches) campo.focus();
})();

// HU-52: revisa el archivo apenas se elige. Si no es PDF/JPG/PNG o pesa demasiado,
// limpia el campo y muestra el mensaje. El servidor vuelve a validar al guardar.
(function () {
    var permitidas = ['pdf', 'jpg', 'jpeg', 'png'];

    function mostrar(campo, mensaje) {
        var span = campo.parentElement.querySelector('[data-valmsg-for="' + campo.name + '"]');
        if (span) {
            span.textContent = mensaje;
            span.classList.toggle('field-validation-error', !!mensaje);
        }
        campo.classList.toggle('input-validation-error', !!mensaje);
        campo.setAttribute('aria-invalid', mensaje ? 'true' : 'false');
    }

    document.addEventListener('change', function (e) {
        var campo = e.target;
        if (!campo.matches || !campo.matches('input[type="file"][data-fn-archivo]')) return;

        var archivo = campo.files && campo.files[0];
        if (!archivo) { mostrar(campo, ''); return; }

        var extension = archivo.name.split('.').pop().toLowerCase();
        var maximo = parseInt(campo.getAttribute('data-fn-max-bytes'), 10);
        var error = '';
        if (permitidas.indexOf(extension) === -1) error = campo.getAttribute('data-fn-msg-formato');
        else if (maximo && archivo.size > maximo) error = campo.getAttribute('data-fn-msg-tamano');

        if (error) { campo.value = ''; mostrar(campo, error); return; }
        mostrar(campo, '');

        // HU-65: igual que el servidor, revisa que el contenido sea de verdad PDF, JPG o PNG
        // (un .txt renombrado a .pdf se rechaza al elegirlo, sin esperar a guardar).
        if (!archivo.slice || !window.FileReader) return;
        var lector = new FileReader();
        lector.onload = function () {
            var b = new Uint8Array(lector.result);
            var valido = extension === 'pdf' ? b[0] === 0x25 && b[1] === 0x50 && b[2] === 0x44 && b[3] === 0x46
                : extension === 'png' ? b[0] === 0x89 && b[1] === 0x50 && b[2] === 0x4E && b[3] === 0x47
                : b[0] === 0xFF && b[1] === 0xD8 && b[2] === 0xFF;
            if (!valido && campo.files[0] === archivo) {
                campo.value = '';
                mostrar(campo, campo.getAttribute('data-fn-msg-contenido') || 'El contenido del archivo no corresponde a un PDF, JPG o PNG válido.');
            }
        };
        lector.readAsArrayBuffer(archivo.slice(0, 8));
    });
})();

// Filtros de fechas (Desde / Hasta): no se puede elegir una fecha futura
// (salvo en formularios con data-fechas-futuras) y
// "Desde" no puede quedar después de "Hasta". El calendario del celular
// respeta min y max; al buscar se revisa de nuevo. El servidor también lo corrige.
(function () {
    var desdeSel = 'input[type="date"][name="desde" i], input[type="date"][name="fechaInicio" i]';
    var hastaSel = 'input[type="date"][name="hasta" i], input[type="date"][name="fechaFin" i]';

    function hoyIso() {
        var d = new Date();
        var m = String(d.getMonth() + 1).padStart(2, '0');
        var dia = String(d.getDate()).padStart(2, '0');
        return d.getFullYear() + '-' + m + '-' + dia;
    }

    // Último día que se puede elegir: hoy, o sin límite si el listado tiene fechas futuras.
    function tope(campo) {
        return campo.form.hasAttribute('data-fechas-futuras') ? '9999-12-31' : hoyIso();
    }

    function ajustar(desde, hasta) {
        var hoy = tope(desde || hasta);
        if (desde) {
            desde.max = hasta && hasta.value && hasta.value < hoy ? hasta.value : hoy;
        }
        if (hasta) {
            hasta.max = hoy;
            if (desde && desde.value) hasta.min = desde.value; else hasta.removeAttribute('min');
        }
    }

    function revisar(desde, hasta) {
        var hoy = tope(desde || hasta);
        [desde, hasta].forEach(function (c) {
            if (!c) return;
            var msg = '';
            if (c.value && c.value > hoy) msg = 'No se puede elegir una fecha futura.';
            c.setCustomValidity(msg);
        });
        if (desde && hasta && desde.value && hasta.value && desde.value > hasta.value) {
            hasta.setCustomValidity('«Hasta» no puede ser antes de «Desde».');
        }
    }

    document.querySelectorAll('form').forEach(function (form) {
        var desde = form.querySelector(desdeSel);
        var hasta = form.querySelector(hastaSel);
        if (!desde && !hasta) return;

        ajustar(desde, hasta);
        [desde, hasta].forEach(function (c) {
            if (!c) return;
            c.addEventListener('change', function () {
                ajustar(desde, hasta);
                revisar(desde, hasta);
                c.reportValidity();
            });
            c.addEventListener('input', function () { c.setCustomValidity(''); });
        });

        form.addEventListener('submit', function (e) {
            revisar(desde, hasta);
            if (!form.checkValidity()) {
                e.preventDefault();
                form.reportValidity();
            }
        });
    });
})();

// Al elegir el período, la lista de fincas y lotes deja solo los que participan en él.
(function () {
    document.querySelectorAll('select[data-filtra-lotes]').forEach(function (periodo) {
        var lotes = document.querySelector(periodo.dataset.filtraLotes);
        if (!lotes) return;
        var todas = Array.from(lotes.options);

        function filtrar() {
            var elegido = lotes.value;
            lotes.replaceChildren.apply(lotes, todas.filter(function (o) {
                return !o.value || !periodo.value || (o.dataset.periodos || '').split(' ').indexOf(periodo.value) !== -1;
            }));
            lotes.value = elegido;
            if (lotes.selectedIndex < 0) lotes.value = '';
        }
        periodo.addEventListener('change', filtrar);
        filtrar();
    });
})();

// Listas de casillas en las que hay que marcar al menos una (data-elige-uno="campo"):
// el aviso sale junto con los demás errores del formulario.
(function () {
    document.querySelectorAll('[data-elige-uno]').forEach(function (lista) {
        var form = lista.closest('form');
        var span = form && form.querySelector('[data-valmsg-for="' + lista.dataset.eligeUno + '"]');
        if (!span) return;
        function marcar(texto) {
            span.textContent = texto;
            span.classList.toggle('field-validation-error', !!texto);
            span.classList.toggle('field-validation-valid', !texto);
        }
        function falta() { return !lista.querySelector('input:checked'); }

        form.addEventListener('submit', function (e) {
            if (!falta()) return;
            e.preventDefault();
            // Después de la validación propia del formulario, que limpia los mensajes.
            setTimeout(function () {
                marcar(lista.dataset.msg);
                if (!form.querySelector('.input-validation-error')) lista.querySelector('input').focus();
            });
        }, true);
        lista.addEventListener('change', function () { if (!falta()) marcar(''); });
    });
})();

// Envío de formularios: pide confirmación si hace falta (data-confirmar), evita
// que un doble toque guarde dos veces y avisa si se sale con cambios sin guardar.
// Va en document para correr después de las validaciones de cada formulario.
(function () {
    var conCambios = false;
    var enviados = [];

    function esFormularioDeDatos(form) {
        return form && form.method === 'post' && form.querySelector('.fn-v2-form-actions');
    }
    ['input', 'change'].forEach(function (evento) {
        document.addEventListener(evento, function (e) {
            if (e.isTrusted && esFormularioDeDatos(e.target.form)) conCambios = true;
        });
    });

    // "Cancelar" ya es una decisión: no se vuelve a preguntar.
    document.addEventListener('click', function (e) {
        if (e.target.closest && e.target.closest('.fn-v2-form-actions a')) conCambios = false;
    });

    window.addEventListener('beforeunload', function (e) {
        if (!conCambios) return;
        e.preventDefault();
        e.returnValue = '';
    });

    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (e.defaultPrevented) return;
        if (form.method !== 'post') return;
        if (form.dataset.enviando) { e.preventDefault(); return; }
        if (form.dataset.confirmar && !confirm(form.dataset.confirmar)) { e.preventDefault(); return; }

        conCambios = false;
        form.dataset.enviando = '1';
        var boton = e.submitter;
        var envio = { form: form, boton: boton, contenido: null };
        enviados.push(envio);
        if (!boton) return;
        boton.setAttribute('aria-disabled', 'true');
        boton.classList.add('is-enviando');
        if (boton.matches('.fn-v2-btn, .fn-btn')) {
            envio.contenido = Array.from(boton.childNodes);
            boton.style.minWidth = boton.offsetWidth + 'px';
            boton.textContent = 'Procesando…';
        }
    });

    // Al volver con "Atrás" el navegador puede mostrar la página tal como quedó.
    window.addEventListener('pageshow', function (e) {
        if (!e.persisted) return;
        enviados.forEach(function (envio) {
            delete envio.form.dataset.enviando;
            if (!envio.boton) return;
            envio.boton.removeAttribute('aria-disabled');
            envio.boton.classList.remove('is-enviando');
            if (envio.contenido) {
                envio.boton.replaceChildren.apply(envio.boton, envio.contenido);
                envio.boton.style.minWidth = '';
            }
        });
        enviados = [];
    });
})();

// HU-64: en el celular, las tablas marcadas con "fn-v2-table-cards" se ven como tarjetas.
// Cada celda toma el nombre de su columna para mostrarlo como etiqueta.
(function () {
    document.querySelectorAll('table.fn-v2-table-cards').forEach(function (tabla) {
        var nombres = [];
        var encabezado = tabla.tHead && tabla.tHead.rows[tabla.tHead.rows.length - 1];
        if (encabezado) {
            Array.prototype.forEach.call(encabezado.cells, function (th) {
                var texto = th.textContent.trim().replace(/\s+/g, ' ');
                for (var i = 0; i < (th.colSpan || 1); i++) nombres.push(texto);
            });
        }
        tabla.querySelectorAll('tbody tr, tfoot tr').forEach(function (fila) {
            var columna = 0;
            Array.prototype.forEach.call(fila.cells, function (celda) {
                if ((celda.colSpan || 1) > 1 || celda.tagName === 'TH') fila.classList.add('fn-v2-card-resumen');
                if (!celda.hasAttribute('data-label') && nombres[columna]) celda.setAttribute('data-label', nombres[columna]);
                if (!celda.textContent.trim() && !celda.querySelector('input, button, a, img, svg')) celda.classList.add('fn-v2-card-vacia');
                if (nombres[columna] === 'Acciones') celda.classList.add('fn-v2-card-acciones');
                columna += celda.colSpan || 1;
            });
        });
    });
})();
