using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Linq;

internal static class Setup {
    static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ryses");
    static readonly string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Ryses";
    static readonly string Menu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Ryses");
    static readonly string Desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Ryses.lnk");
    static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
    static string Exe { get { return Path.Combine(Root, "publicar", "Ryses.exe"); } }
    static bool Removing = false;
    static bool Quiet = false;
    [STAThread] static void Main(string[] args) {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        Removing = args.Contains("--uninstall");
        Quiet = args.Contains("--quiet");
        if (Removing && !args.Contains("--worker")) {
            try {
                string temp = Path.Combine(Path.GetTempPath(), "Ryses-uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(Application.ExecutablePath, temp);
                Process.Start(new ProcessStartInfo(temp, "--uninstall --worker" + (Quiet ? " --quiet" : "")) { UseShellExecute = true });
            } catch (Exception e) { MessageBox.Show(e.Message, "Ryses"); }
            return;
        }
        bool created;
        using (var mutex = new Mutex(true, @"Local\Ryses.Instalando", out created)) {
            if (!created) { MessageBox.Show("Ya hay una instalación o actualización en curso.", "Ryses"); return; }
            if (Quiet && Removing) { try { Remove(); } catch { Environment.ExitCode=1; } return; }
            Application.Run(new SetupWindow());
        }
    }
    static void EnsureSafe(string path) {
        string root = Path.GetFullPath(Root);
        string full = Path.GetFullPath(path);
        if (!full.Equals(root, StringComparison.OrdinalIgnoreCase) && !full.StartsWith(root + ".", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Ruta de instalación no válida.");
        if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("La carpeta es un enlace.");
    }
    static void CloseRequired() {
        foreach (var p in Process.GetProcessesByName("Ryses").Concat(Process.GetProcessesByName("scrcpy")).Concat(Process.GetProcessesByName("RysesDriver"))) {
            using (p) { try {
                if (p.MainModule.FileName.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Cierra Ryses y sus sesiones de teléfono antes de continuar.");
            } catch (System.ComponentModel.Win32Exception) { } }
        }
    }
    static bool RuntimePresent() {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] roots = {
            Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"),
            Path.Combine(local, "Microsoft", "dotnet"),
            Path.Combine(local, "Programs", "dotnet")
        };
        foreach (string root in roots.Where(x => !String.IsNullOrWhiteSpace(x))) {
            string dir = Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
            if (Directory.Exists(dir) && Directory.GetDirectories(dir, "10.*").Any()) return true;
        }
        return false;
    }
    static void Shortcut(string path) {
        var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        var sc = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[]{path});
        Action<string,object> set = (n,v) => sc.GetType().InvokeMember(n, BindingFlags.SetProperty, null, sc, new object[]{v});
        set("TargetPath", Exe); set("WorkingDirectory", Path.GetDirectoryName(Exe));
        set("IconLocation", Path.Combine(Root,"assets","img","ryses-app.ico") + ",0");
        set("Description","Controla Android y iPhone desde Windows");
        sc.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
    }
    static void Register(bool desktop) {
        Directory.CreateDirectory(Menu); Shortcut(Path.Combine(Menu,"Ryses.lnk"));
        if (desktop) Shortcut(Desktop);
        using (var k = Registry.CurrentUser.CreateSubKey(Key)) {
            string uninstall = "\"" + Path.Combine(Root,"Desinstalar Ryses.exe") + "\" --uninstall";
            k.SetValue("DisplayName","Ryses"); k.SetValue("Publisher","Arisest505"); k.SetValue("DisplayVersion",Version);
            k.SetValue("InstallLocation",Root); k.SetValue("DisplayIcon",Exe + ",0");
            k.SetValue("UninstallString",uninstall); k.SetValue("QuietUninstallString",uninstall + " --quiet");
            k.SetValue("NoModify",1); k.SetValue("NoRepair",1); k.SetValue("InstallDate",DateTime.Now.ToString("yyyyMMdd"));
            k.SetValue("EstimatedSize",(int)Math.Min(int.MaxValue,Directory.EnumerateFiles(Root,"*",SearchOption.AllDirectories).Sum(f=>new FileInfo(f).Length)/1024));
        }
    }
    static void Install(bool desktop, Action<int,string> report) {
        CloseRequired(); EnsureSafe(Root);
        if (Directory.Exists(Root) && !File.Exists(Exe)) throw new IOException("La carpeta existente no contiene Ryses.");
        string stage=Root+".new-"+Guid.NewGuid().ToString("N"), backup=Root+".old-"+Guid.NewGuid().ToString("N");
        EnsureSafe(stage); EnsureSafe(backup); Directory.CreateDirectory(stage);
        bool moved=false, installed=false;
        try {
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            using (var zip=new ZipArchive(stream,ZipArchiveMode.Read)) {
                int count=0;
                foreach (var entry in zip.Entries) {
                    string file=Path.GetFullPath(Path.Combine(stage,entry.FullName));
                    if (!file.StartsWith(stage+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new IOException("Archivo no válido.");
                    if (String.IsNullOrEmpty(entry.Name)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    entry.ExtractToFile(file);
                    if (++count%50==0) report(5+count*80/zip.Entries.Count,"Instalando archivos…");
                }
            }
            if (!File.Exists(Path.Combine(stage,"publicar","Ryses.exe"))) throw new IOException("Paquete incompleto.");
            using (var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("uninstall.exe"))
            using (var output=File.Create(Path.Combine(stage,"Desinstalar Ryses.exe"))) input.CopyTo(output);
            CloseRequired();
            if (Directory.Exists(Root)) { Directory.Move(Root,backup); moved=true; }
            Directory.Move(stage,Root); installed=true;
            Register(desktop); report(100,"Ryses está instalado.");
        } catch {
            if (installed && Directory.Exists(Root)) Directory.Delete(Root,true);
            if (moved && Directory.Exists(backup)) Directory.Move(backup,Root);
            throw;
        } finally { if (Directory.Exists(stage)) try { Directory.Delete(stage,true); } catch {} }
        if (moved) try { Directory.Delete(backup,true); } catch {}
    }
    static void Remove() {
        CloseRequired(); EnsureSafe(Root);
        if (Directory.Exists(Root) && !File.Exists(Exe)) throw new IOException("No se encontró la instalación de Ryses.");
        if (Directory.Exists(Root)) Directory.Delete(Root,true);
        if (File.Exists(Path.Combine(Menu,"Ryses.lnk"))) File.Delete(Path.Combine(Menu,"Ryses.lnk"));
        if (Directory.Exists(Menu) && !Directory.EnumerateFileSystemEntries(Menu).Any()) Directory.Delete(Menu);
        if (File.Exists(Desktop)) File.Delete(Desktop);
        Registry.CurrentUser.DeleteSubKeyTree(Key,false);
    }
    sealed class SetupWindow : Form {
        Label status; ProgressBar progress; Button action; CheckBox desktop; bool done, busy;
        public SetupWindow() {
            Text = Removing ? "Desinstalar Ryses" : "Instalar Ryses " + Version;
            Size=new Size(560,340); StartPosition=FormStartPosition.CenterScreen; FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
            BackColor=Color.FromArgb(20,20,23); ForeColor=Color.White; Font=new Font("Segoe UI",10); AutoScaleMode=AutoScaleMode.Dpi;
            try { Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch {}
            var title=new Label(){Text="Ryses",Font=new Font("Segoe UI",28,FontStyle.Bold),AutoSize=true,Location=new Point(26,22)};
            var intro=new Label(){Text=Removing?"Quitar Ryses de Windows. Tus perfiles y configuración se conservan.":"Android y iPhone en tu PC\nInstalación para tu usuario de Windows.",Size=new Size(495,55),Location=new Point(29,83),ForeColor=Color.Silver};
            status=new Label(){Text=Removing?"Cierra Ryses antes de continuar.":Root,Size=new Size(495,44),Location=new Point(29,146),ForeColor=Color.Gainsboro};
            progress=new ProgressBar(){Location=new Point(29,195),Size=new Size(490,14),Visible=false};
            desktop=new CheckBox(){Text="Crear acceso directo en el escritorio",AutoSize=true,Checked=true,Location=new Point(29,218),Visible=!Removing};
            action=new Button(){Text=Removing?"Desinstalar":"Instalar",Size=new Size(150,40),Location=new Point(369,246),BackColor=Color.White,ForeColor=Color.Black,FlatStyle=FlatStyle.Flat};
            Controls.AddRange(new Control[]{title,intro,status,progress,desktop,action});
            action.Click+=async (s,e)=>{
                if(done){ if(!Removing) Process.Start(new ProcessStartInfo(Exe){WorkingDirectory=Path.GetDirectoryName(Exe)}); Close(); return; }
                if(!Removing && !RuntimePresent()) {
                    MessageBox.Show("Instala .NET Desktop Runtime 10 x64 desde Microsoft y vuelve a pulsar Instalar.","Requisito de Ryses");
                    Process.Start("https://dotnet.microsoft.com/download/dotnet/10.0"); return;
                }
                action.Enabled=false; busy=true; progress.Visible=true; bool shortcut=desktop.Checked;
                try { await Task.Run(()=> { if(Removing) Remove(); else Install(shortcut,(n,msg)=>Invoke(new Action(()=>{progress.Value=n;status.Text=msg;}))); });
                    done=true; progress.Value=100; status.Text=Removing?"Ryses se ha desinstalado.":"Ryses está instalado y registrado en Windows."; action.Text=Removing?"Cerrar":"Abrir Ryses";
                } catch(Exception ex) {status.Text=ex.Message; progress.Value=0;}
                finally {busy=false;action.Enabled=true;}
            };
            FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
        }
    }
}
