using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Ryses.App;

/// <summary>
/// Prepara esta PC para el video Legacy (alta calidad) con el ayudante RysesDriver.exe.
/// Se autoriza una sola vez (permiso de administrador): el ayudante se copia a Archivos de programa y deja la
/// tarea «Ryses\PrepararLegacy», que el motor inicia sin avisos cada vez que el iPhone entra en Legacy.
/// </summary>
public static class PreparadorLegacy
{
    public const string Tarea = @"Ryses\PrepararLegacy";
    public static string Ayudante => Path.Combine(AppContext.BaseDirectory, "RysesDriver.exe");

    public const string TareaReinicio = @"Ryses\ReiniciarIphone";

    /// <summary>true si las dos tareas ya existen (la PC ya se preparó con esta versión del ayudante).</summary>
    public static async Task<bool> PreparadaAsync() => await ExisteAsync(Tarea) && await ExisteAsync(TareaReinicio);

    private static async Task<bool> ExisteAsync(string tarea)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{tarea}\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
            await p.WaitForExitAsync();
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>Corre el ayudante con permiso de administrador (Windows lo pregunta). null = el usuario canceló.</summary>
    public static async Task<bool?> EjecutarAsync(string orden)
    {
        if (!File.Exists(Ayudante)) throw new FileNotFoundException("Falta RysesDriver.exe junto a Ryses");
        var usuario = Environment.UserDomainName + "\\" + Environment.UserName;
        var psi = new ProcessStartInfo(Ayudante, orden == "instalar" ? $"instalar \"{usuario}\"" : orden)
        { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        try
        {
            using var p = Process.Start(psi)!;
            await p.WaitForExitAsync();
            return p.ExitCode == 0;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return null; }
    }
}
