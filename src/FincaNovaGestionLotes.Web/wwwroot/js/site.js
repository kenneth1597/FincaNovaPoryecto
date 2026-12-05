(function () {
    var boton = document.getElementById('fnMenuButton');
    var fondo = document.getElementById('fnBackdrop');
    if (!boton || !fondo) return;

    function abrir(abierto) {
        document.body.classList.toggle('fn-sidebar-open', abierto);
        boton.setAttribute('aria-expanded', abierto ? 'true' : 'false');
    }

    boton.addEventListener('click', function () {
        abrir(!document.body.classList.contains('fn-sidebar-open'));
    });

    fondo.addEventListener('click', function () {
        abrir(false);
    });

    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') abrir(false);
    });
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

        if (error) campo.value = '';
        mostrar(campo, error);
    });
})();

// Filtros de fechas (Desde / Hasta): no se puede elegir una fecha futura y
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

    function ajustar(desde, hasta) {
        var hoy = hoyIso();
        if (desde) {
            desde.max = hasta && hasta.value && hasta.value < hoy ? hasta.value : hoy;
        }
        if (hasta) {
            hasta.max = hoy;
            if (desde && desde.value) hasta.min = desde.value; else hasta.removeAttribute('min');
        }
    }

    function revisar(desde, hasta) {
        var hoy = hoyIso();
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
