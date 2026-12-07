using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.Services.Produccion;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

public class PesosProcesadoController : PesosControllerBase<PesoProcesado>
{
    public PesosProcesadoController(AppDbContext db, IAuditService audit, ControlProduccionService control)
        : base(db, audit, control) { }

    protected override TextosPeso Textos { get; } = new(
        Titulo: "Peso del café procesado",
        Subtitulo: "Café oro: ya trillado y listo para tostar, por lote y período productivo.",
        Registrar: "Registrar peso procesado",
        Editar: "Editar peso procesado",
        Ayuda: "Anota el peso del café de un lote después de trillarlo.",
        EtiquetaPeso: "Peso del café trillado (kg)",
        Columna: "Peso procesado",
        TipoCafe: "de café procesado",
        Vacio: "No hay pesos de café procesado para este filtro.",
        VacioAyuda: "Registra el peso final cuando el café de un lote ya esté trillado.",
        EjemploPeso: "Ej. 180,25…",
        EjemploNota: "Ej. Calidad, tipo de beneficiado o cualquier detalle…",
        Nombre: "peso procesado");
}
