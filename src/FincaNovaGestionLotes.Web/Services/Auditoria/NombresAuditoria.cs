using System.Globalization;
using System.Text.RegularExpressions;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain.Auditoria;
using FincaNovaGestionLotes.Web.Domain.Enfermedades;
using FincaNovaGestionLotes.Web.Domain.Finanzas;
using FincaNovaGestionLotes.Web.Domain.Inventario;
using FincaNovaGestionLotes.Web.Domain.Pagos;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Services.Auditoria;

/// <summary>
/// Cambia los números internos de los textos de la bitácora por nombres («Terreno: 1» → «Terreno: Lote-01 · El Alto»).
/// Se usa al guardar los registros nuevos y al mostrar los viejos, que no se pueden modificar.
/// </summary>
public partial class NombresAuditoria
{
    private enum Tipo { Terreno, Colaborador, Periodo, Categoria }

    private static readonly Dictionary<string, string> Entidades = new()
    {
        [nameof(MovimientoInventario)] = "Movimiento de inventario",
        [nameof(PagoColaborador)] = "Pago a colaborador",
        [nameof(PeriodoProductivo)] = "Período productivo",
        [nameof(PesoProcesado)] = "Peso procesado",
        [nameof(PesoSecado)] = "Peso de secado",
        [nameof(Recoleccion)] = "Recolección",
        [nameof(TratamientoEnfermedad)] = "Tratamiento de enfermedad"
    };

    private static readonly Dictionary<string, string> Campos = new()
    {
        ["Monto"] = "Monto: ₡",
        ["PrecioUnitario"] = "Precio unitario: ₡",
        ["Cantidad"] = "Cantidad: ",
        ["Comprador"] = "Comprador: ",
        ["Descripcion"] = "Descripción: ",
        ["StockMinimo"] = "Existencia mínima: "
    };

    private readonly AppDbContext _db;

    public NombresAuditoria(AppDbContext db) => _db = db;

    /// <summary>Nombre para mostrar de la entidad: «PeriodoProductivo» → «Período productivo».</summary>
    public static string Entidad(string entidad) => Entidades.GetValueOrDefault(entidad, entidad);

    /// <summary>Entidades cuyo nombre visible contiene el texto, sin importar tildes ni mayúsculas.</summary>
    public static List<string> EntidadesQueContienen(string texto) => Entidades
        .Where(e => CultureInfo.InvariantCulture.CompareInfo.IndexOf(e.Value, texto,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
        .Select(e => e.Key).ToList();

    public async Task TraducirAsync(IReadOnlyCollection<AuditLog> registros)
    {
        // Primero se reúnen los números que aparecen, para buscar todos los nombres de una vez.
        var ids = Enum.GetValues<Tipo>().ToDictionary(t => t, _ => new HashSet<int>());
        Aplicar(registros, (tipo, id) => { ids[tipo].Add(id); return ""; }, guardar: false);

        var nombres = new Dictionary<(Tipo, int), string>();
        async Task Buscar(Tipo tipo, Func<List<int>, IQueryable<KeyValuePair<int, string>>> consulta)
        {
            if (ids[tipo].Count == 0) return;
            foreach (var (id, nombre) in await consulta(ids[tipo].ToList()).ToListAsync())
                nombres[(tipo, id)] = nombre;
        }
        await Buscar(Tipo.Terreno, x => _db.Terrenos.Where(t => x.Contains(t.Id))
            .Select(t => new KeyValuePair<int, string>(t.Id, t.Codigo + " · " + t.Nombre)));
        await Buscar(Tipo.Colaborador, x => _db.Colaboradores.Where(c => x.Contains(c.Id))
            .Select(c => new KeyValuePair<int, string>(c.Id, c.Nombre)));
        await Buscar(Tipo.Periodo, x => _db.PeriodosProductivos.Where(p => x.Contains(p.Id))
            .Select(p => new KeyValuePair<int, string>(p.Id, "«" + p.Nombre + "»")));
        await Buscar(Tipo.Categoria, x => _db.CategoriasGasto.Where(c => x.Contains(c.Id))
            .Select(c => new KeyValuePair<int, string>(c.Id, c.Nombre)));

        Aplicar(registros, (tipo, id) => nombres.GetValueOrDefault((tipo, id), "(ya no existe)"), guardar: true);
    }

    private static void Aplicar(IEnumerable<AuditLog> registros, Func<Tipo, int, string> nombre, bool guardar)
    {
        foreach (var r in registros)
        {
            var descripcion = Descripcion(r.Entidad, r.Descripcion, nombre);
            var anterior = Valor(r.Entidad, r.ValorAnterior, nombre);
            var nuevo = Valor(r.Entidad, r.ValorNuevo, nombre);
            if (guardar) (r.Descripcion, r.ValorAnterior, r.ValorNuevo) = (descripcion, anterior, nuevo);
        }
    }

    // «Registro de enfermedad Roya en el lote 1», «… (180 kg) en terreno 1».
    private static string? Descripcion(string entidad, string? texto, Func<Tipo, int, string> nombre) =>
        texto is null || entidad is not (nameof(Enfermedad) or nameof(PeriodoProductivo) or nameof(PesoSecado) or nameof(PesoProcesado))
            ? texto
            : LugarAlFinal().Replace(texto, m => $"{m.Groups[1].Value} {nombre(Tipo.Terreno, int.Parse(m.Groups[2].Value))}");

    private static string? Valor(string entidad, string? texto, Func<Tipo, int, string> nombre)
    {
        if (string.IsNullOrEmpty(texto)) return texto;
        switch (entidad)
        {
            case nameof(Recoleccion) or nameof(PesoSecado) or nameof(PesoProcesado):
                return CampoConId().Replace(texto, m => $"{m.Groups[1].Value}: " + nombre(m.Groups[1].Value switch
                {
                    "Colaborador" => Tipo.Colaborador,
                    "Terreno" => Tipo.Terreno,
                    _ => Tipo.Periodo
                }, int.Parse(m.Groups[2].Value)));

            // Fincas y lotes asignados a un período: «1,2,9».
            case nameof(PeriodoProductivo) when ListaDeIds().IsMatch(texto):
                return string.Join(", ", texto.Split(',').Select(id => nombre(Tipo.Terreno, int.Parse(id))));

            case nameof(Gasto) or nameof(Venta) or "Insumo":
                texto = Categoria().Replace(texto, m => "Categoría: " + nombre(Tipo.Categoria, int.Parse(m.Groups[1].Value)));
                texto = Activo().Replace(texto, m => m.Groups[1].Value == "True" ? "Activo: Sí" : "Activo: No");
                return CampoPegado().Replace(texto, m => Campos[m.Groups[1].Value]);

            default:
                return texto;
        }
    }

    [GeneratedRegex(@"\b(en|para)(?: el lote| terreno) (\d{1,9})$")]
    private static partial Regex LugarAlFinal();

    [GeneratedRegex(@"(?<=^|; )(Colaborador|Terreno|Período): (\d{1,9})(?=;|$)")]
    private static partial Regex CampoConId();

    [GeneratedRegex(@"^\d{1,9}(,\d{1,9})*$")]
    private static partial Regex ListaDeIds();

    [GeneratedRegex(@"(?<=^|; )CategoriaGastoId=(\d{1,9})(?=;|$)")]
    private static partial Regex Categoria();

    [GeneratedRegex(@"(?<=^|; )Activo=(True|False)(?=;|$)")]
    private static partial Regex Activo();

    [GeneratedRegex(@"(?<=^|; )(Monto|PrecioUnitario|Cantidad|Comprador|Descripcion|StockMinimo)=")]
    private static partial Regex CampoPegado();
}
