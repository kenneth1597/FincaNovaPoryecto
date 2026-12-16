using DocumentFormat.OpenXml.Wordprocessing;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Model;
using static System.Runtime.InteropServices.JavaScript.JSType;

@model FincaNovaGestionLotes.Web.Models.CambiarPasswordInicialViewModel
@{ ViewData["Title"] = "Cambiar contraseña"; }

< div class= "fn-v2" >
    < header class= "fn-v2-header" >
        < h1 class= "fn-v2-title" > Defina su contraseña</h1>
        <p class= "fn-v2-subtitle" > Ingresó con una contraseña temporal. Por seguridad, elija una propia para continuar.</p>
    </header>

    <form method="post" asp-action="CambiarPasswordInicial" style="max-width: 420px">
        <div asp-validation-summary="ModelOnly" class= "text-danger" ></ div >

        < div class= "fn-v2-field" >
            < label asp -for= "NewPassword" class= "fn-v2-label" ></ label >
            < input asp -for= "NewPassword" class= "fn-v2-control" autocomplete = "new-password" />
            < span asp - validation -for= "NewPassword" class= "text-danger" ></ span >
        </ div >

        < div class= "fn-v2-field" >
            < label asp -for= "ConfirmPassword" class= "fn-v2-label" ></ label >
            < input asp -for= "ConfirmPassword" class= "fn-v2-control" autocomplete = "new-password" />
            < span asp - validation -for= "ConfirmPassword" class= "text-danger" ></ span >
        </ div >

        < button type = "submit" class= "fn-v2-btn fn-v2-btn-primary" > Guardar contraseña </ button >
        < a asp - action = "Logout" class= "fn-v2-link" > Cerrar sesión </ a >
    </ form >
</ div >

@section Scripts {
    <partial name="_ValidationScriptsPartial" />
}