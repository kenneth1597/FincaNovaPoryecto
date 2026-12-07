using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.Services.Produccion;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

public class PesosSecadoController : PesosControllerBase<PesoSecado>
{
    public PesosSecadoController(AppDbContext db, IAuditService audit, ControlProduccionService control)
        : base(db, audit, control) { }

    protected override TextosPeso Textos { get; } = new(
        Titulo: "Peso después del secado",
        Subtitulo: "Café ya seco, con la humedad adecuada para almacenarlo, por lote y período productivo.",
        Registrar: "Registrar peso de secado",
        Editar: "Editar peso de secado",
        Ayuda: "Anota el peso del café de un lote cuando termina el secado.",
        EtiquetaPeso: "Peso del café seco (kg)",
        Columna: "Peso seco",
        TipoCafe: "de café seco",
        Vacio: "No hay pesos de secado para este filtro.",
        VacioAyuda: "Registra el peso del café cuando termine el secado de un lote.",
        EjemploPeso: "Ej. 250,50…",
        EjemploNota: "Ej. Humedad final, si fue en patio o en secadora…",
        Nombre: "peso de secado");
}
