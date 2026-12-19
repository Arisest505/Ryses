using System.IO;
using System.Windows;
using Ryses.App.Ventanas;

namespace Ryses.App;

/// <summary>Editor de controles: capa sobre la imagen + panel lateral con herramientas y perfiles.</summary>
public sealed partial class SesionJuego
{
    private EditorMapeo? _editor;
    private PanelMapeo? _panel;
    private DateTime _avisoSinGuardar;

    public EditorMapeo? Editor => _editor;
    public bool Editando => _editor != null;
    public bool Vertical => _vertical;

    public void EditarMapeo()
    {
        if (!Abierta || Video.Hwnd == IntPtr.Zero) { _c.Anotar("Abre primero la imagen del iPhone", "aviso"); return; }
        if (_editor != null) { _editor.Activate(); return; }
        Mapeo.Desactivar();
        var nombre = string.IsNullOrWhiteSpace(_c.Config.MapeadorPerfilIphone) ? (Mapeo.Perfil?.Nombre ?? "Mi mapeo") : _c.Config.MapeadorPerfilIphone;
        _base ??= PerfilMapeo.Nuevo(nombre);
        _editor = new EditorMapeo(CopiaParaEditar());
        _panel ??= new PanelMapeo(this, _c);
        _editor.Cambio += () => _panel?.Refrescar();
        _capa?.Hide();
        _editor.Show();
        _panel.Show();
        // El panel empuja la imagen: se le reserva su franja entre la imagen y la barra lateral
        if (_barra != null && _barra.IsVisible) _barra.Reservar(_panel.AnchoPx);
        else _panel.ColocarAlLado(Video.Hwnd);
        _editor.Seguir(ZonaImagen(Video.Hwnd));
        _editor.Activate();
        _panel.Refrescar();
        RefrescarBarra();
    }

    private PerfilMapeo CopiaParaEditar()
    {
        var copia = (_base ?? PerfilMapeo.Nuevo("Mi mapeo")).Disposicion(_vertical).Clonar();
        copia.Vertical = null;
        return copia;
    }

    /// <summary>Cerrar con cambios sin guardar pide un segundo clic (o Guardar).</summary>
    public void CerrarEditorPreguntando()
    {
        if (_editor?.Modificado == true && DateTime.Now - _avisoSinGuardar > TimeSpan.FromSeconds(5))
        {
            _avisoSinGuardar = DateTime.Now;
            _c.Anotar("Tienes cambios sin guardar: pulsa Guardar, o cierra otra vez para descartarlos", "aviso");
            return;
        }
        CerrarEditor();
        if (Video.Hwnd != IntPtr.Zero) Win32.SetForegroundWindow(Video.Hwnd);
        RefrescarEstado();
    }

    private void CerrarEditor()
    {
        if (_editor == null) return;
        var ed = _editor;
        var panel = _panel;
        _editor = null;
        panel?.Refrescar();
        ed.Close();
        panel?.Hide();
        _barra?.Reservar(0);   // la imagen recupera el espacio del panel
        RefrescarBarra();
    }

    // ------------------------------------------------------------------ Guardar / restablecer

    public void GuardarEditor()
    {
        if (_editor == null) return;
        var editado = _editor.Perfil.Clonar();
        editado.Botones.RemoveAll(b => string.IsNullOrEmpty(b.Tecla));
        var img = ZonaImagen(Video.Hwnd);
        if (img.Alto > 0) editado.AspectoOrigen = (double)img.Ancho / img.Alto;
        PerfilMapeo p;
        if (_vertical) { p = _base ?? PerfilMapeo.Nuevo(editado.Nombre); p.Vertical = editado; }
        else { editado.Vertical = _base?.Vertical; p = editado; }
        var nombre = Controlador.NombreArchivo(string.IsNullOrWhiteSpace(_c.Config.MapeadorPerfilIphone) ? p.Nombre : _c.Config.MapeadorPerfilIphone);
        try
        {
            p.Guardar(Path.Combine(Rutas.CarpetaMapeosRyses, nombre + ".json"));
            _base = p;
            _c.Config.MapeadorPerfilIphone = nombre;
            _c.Guardar();
            _c.CargarMapeador();
            AplicarOrientacion();
            _editor.Cargar(CopiaParaEditar());
            _c.Anotar($"Controles {(_vertical ? "verticales" : "horizontales")} guardados en «{nombre}»", "ok");
        }
        catch (Exception ex) { _c.Anotar("No se pudo guardar el mapeo: " + ex.Message, "error"); }
    }

    public void RestablecerEditor()
    {
        _base = CargarPerfilMapeo() ?? PerfilMapeo.Nuevo(_c.Config.MapeadorPerfilIphone);
        _editor?.Cargar(CopiaParaEditar());
        _c.Anotar("Cambios descartados: se volvió a cargar el perfil guardado", "info");
    }

    // ------------------------------------------------------------------ Perfiles

    public void ElegirPerfilEditor(string nombre)
    {
        if (nombre == _c.Config.MapeadorPerfilIphone) return;
        if (!_c.PuedeCambiarMapeo(nombre)) return;
        if (_editor?.Modificado == true) GuardarEditor();   // no se pierden cambios al cambiar de perfil
        _c.Config.MapeadorPerfilIphone = nombre;
        _c.Guardar();
        _base = CargarPerfilMapeo();
        AplicarOrientacion();
        _editor?.Cargar(CopiaParaEditar());
    }

    public void NuevoPerfilEditor(string nombre)
    {
        if (!_c.PuedeCrearMapeo()) return;
        if (_editor?.Modificado == true) GuardarEditor();
        nombre = Controlador.NombreMapeoLibre(nombre);
        var p = PerfilMapeo.Nuevo(nombre);
        try { p.Guardar(Path.Combine(Rutas.CarpetaMapeosRyses, nombre + ".json")); }
        catch (Exception ex) { _c.Anotar("No se pudo crear el perfil: " + ex.Message, "error"); return; }
        _c.Config.MapeadorPerfilIphone = nombre;
        _c.Guardar();
        _c.CargarMapeador();
        _base = p;
        AplicarOrientacion();
        _editor?.Cargar(CopiaParaEditar());
        _c.Anotar($"Perfil «{nombre}» creado", "ok");
    }

    public void RenombrarPerfilEditor(string nuevo)
    {
        var viejo = _c.Config.MapeadorPerfilIphone;
        nuevo = Controlador.NombreArchivo(nuevo);
        if (nuevo == viejo || string.IsNullOrEmpty(viejo)) return;
        nuevo = Controlador.NombreMapeoLibre(nuevo);
        try
        {
            var p = _base ?? CargarPerfilMapeo() ?? PerfilMapeo.Nuevo(nuevo);
            p.Nombre = nuevo;
            p.Guardar(Path.Combine(Rutas.CarpetaMapeosRyses, nuevo + ".json"));
            var propio = Path.Combine(Rutas.CarpetaMapeosRyses, viejo + ".json");
            if (File.Exists(propio)) File.Delete(propio);   // solo se borran perfiles propios
            _base = p;
        }
        catch (Exception ex) { _c.Anotar("No se pudo renombrar: " + ex.Message, "error"); return; }
        _c.Config.MapeadorPerfilIphone = nuevo;
        _c.Guardar();
        _c.CargarMapeador();
        _c.Anotar($"Perfil renombrado a «{nuevo}»", "ok");
    }

    public void EliminarPerfilEditor()
    {
        var nombre = _c.Config.MapeadorPerfilIphone;
        var propio = Path.Combine(Rutas.CarpetaMapeosRyses, nombre + ".json");
        if (!File.Exists(propio)) { _c.Anotar("Ese perfil no está en la carpeta de mapeos de Ryses: no se borra", "aviso"); return; }
        try { File.Delete(propio); }
        catch (Exception ex) { _c.Anotar("No se pudo eliminar: " + ex.Message, "error"); return; }
        _c.CargarMapeador();
        _c.Config.MapeadorPerfilIphone = _c.PerfilesMapeador.FirstOrDefault() ?? "";
        _c.Guardar();
        _base = CargarPerfilMapeo();
        AplicarOrientacion();
        _editor?.Cargar(CopiaParaEditar());
        _c.Anotar($"Perfil «{nombre}» eliminado", "ok");
    }

    public void ImportarEnEditor()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Importar controles",
            Filter = "Configuraciones de controles (*.cfg;*.json)|*.cfg;*.json|BlueStacks (*.cfg)|*.cfg|Ryses (*.json)|*.json",
        };
        if (dlg.ShowDialog(_panel) != true) return;
        if (_editor?.Modificado == true) GuardarEditor();
        if (_c.ImportarMapeo(dlg.FileName) == null) return;
        _base = CargarPerfilMapeo();
        AplicarOrientacion();
        _editor?.Cargar(CopiaParaEditar());
    }

    public void ExportarDesdeEditor()
    {
        var nombre = string.IsNullOrEmpty(_c.Config.MapeadorPerfilIphone) ? "mapeo" : _c.Config.MapeadorPerfilIphone;
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Exportar controles", FileName = nombre + ".json", Filter = "Perfil de Ryses (*.json)|*.json" };
        if (dlg.ShowDialog(_panel) != true) return;
        try
        {
            var p = (_base ?? PerfilMapeo.Nuevo(nombre)).Clonar();
            if (_editor != null)
            {
                var actual = _editor.Perfil.Clonar();
                if (_vertical) p.Vertical = actual; else { actual.Vertical = p.Vertical; p = actual; }
            }
            p.Guardar(dlg.FileName);
            _c.Anotar("Perfil exportado: " + Path.GetFileName(dlg.FileName), "ok");
        }
        catch (Exception ex) { _c.Anotar("No se pudo exportar: " + ex.Message, "error"); }
    }
}
