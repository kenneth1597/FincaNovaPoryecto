// Mensajes de jQuery Validate en español (por defecto vienen en inglés).
// Solo se usan cuando el campo no trae su propio mensaje.
(function ($) {
    if (!$ || !$.validator) return;
    $.extend($.validator.messages, {
        required: 'Este campo es obligatorio.',
        remote: 'Revise este campo.',
        email: 'Escriba un correo válido.',
        url: 'Escriba una dirección web válida.',
        date: 'Escriba una fecha válida.',
        dateISO: 'Escriba una fecha válida.',
        number: 'Escriba un número válido.',
        digits: 'Escriba solo números.',
        equalTo: 'Los valores no coinciden.',
        maxlength: $.validator.format('No puede pasar de {0} caracteres.'),
        minlength: $.validator.format('Debe tener al menos {0} caracteres.'),
        rangelength: $.validator.format('Debe tener entre {0} y {1} caracteres.'),
        range: $.validator.format('Debe estar entre {0} y {1}.'),
        max: function (limite, campo) {
            return campo && campo.type === 'date'
                ? 'La fecha no puede ser posterior al ' + fecha(limite) + '.'
                : 'Debe ser menor o igual a ' + limite + '.';
        },
        min: function (limite, campo) {
            return campo && campo.type === 'date'
                ? 'La fecha no puede ser anterior al ' + fecha(limite) + '.'
                : 'Debe ser mayor o igual a ' + limite + '.';
        },
        step: $.validator.format('Escriba un múltiplo de {0}.')
    });

    function fecha(iso) {
        var p = String(iso).split('-');
        return p.length === 3 ? p[2] + '/' + p[1] + '/' + p[0] : iso;
    }
})(window.jQuery);
