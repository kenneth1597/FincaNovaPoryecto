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
