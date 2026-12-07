// Mensajes de jQuery Validate en español (por defecto vienen en inglés).
// Solo se usan cuando el campo no trae su propio mensaje.
(function ($) {
    if (!$ || !$.validator) return;
    $.extend($.validator.messages, {
        required: 'Este campo es obligatorio.',
        remote: 'Revisa este campo.',
        email: 'Escribe un correo válido.',
        url: 'Escribe una dirección web válida.',
        date: 'Escribe una fecha válida.',
        dateISO: 'Escribe una fecha válida.',
        number: 'Escribe un número válido.',
        digits: 'Escribe solo números.',
        equalTo: 'Los valores no coinciden.',
        maxlength: $.validator.format('No puede pasar de {0} caracteres.'),
        minlength: $.validator.format('Debe tener al menos {0} caracteres.'),
        rangelength: $.validator.format('Debe tener entre {0} y {1} caracteres.'),
        range: $.validator.format('Debe estar entre {0} y {1}.'),
        max: function (limite, campo) {
            return campo && campo.type === 'date'
                ? 'La fecha no puede ser posterior al ' + fecha(limite) + '.'
                : 'Debe ser menor o igual a ' + String(limite).replace('.', ',') + '.';
        },
        min: function (limite, campo) {
            return campo && campo.type === 'date'
                ? 'La fecha no puede ser anterior al ' + fecha(limite) + '.'
                : 'Debe ser mayor o igual a ' + String(limite).replace('.', ',') + '.';
        },
        step: $.validator.format('Escribe un múltiplo de {0}.')
    });

    function fecha(iso) {
        var p = String(iso).split('-');
        return p.length === 3 ? p[2] + '/' + p[1] + '/' + p[0] : iso;
    }
})(window.jQuery);
