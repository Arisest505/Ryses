using System.IO;
using System.IO.Compression;
using Ryses.App;
using Driver = Ryses.Driver.Program;

var n = 0;
void Test(bool ok, string nombre)
{
    if (!ok) throw new Exception(nombre);
    Console.WriteLine($"{++n} OK {nombre}");
}
void Rechaza(Action accion, string nombre)
{
    try { accion(); } catch (InvalidDataException) { Test(true,nombre); return; }
    throw new Exception(nombre);
}
var temp = Directory.CreateTempSubdirectory("Ryses-test-").FullName;
try
{
    var info = new Actualizacion { Remota="v0.2.6", Paquete="https://github.com/Arisest505/Ryses/releases/download/v0.2.6/Ryses-0.2.6.zip", HuellaPaquete=new string('3',64) };
    Test(Actualizador.Verificable(info),"URL y formato de huella");
    Test(!Actualizador.Verificable(info with { HuellaPaquete="" }),"sin huella");
    Test(!Actualizador.Verificable(info with { HuellaPaquete=new string('g',64) }),"huella no hexadecimal");
    Test(!Actualizador.Verificable(info with { Paquete="https://example.org/otra.zip" }),"origen incorrecto");
    Test(Actualizador.NotasLocales("v0.2.6").Count == 2,"notas de versión");
    Test(!new Config().RegistrosDetallados,"privacidad inicial");
    Test(!Suscripcion.Validar("", DateTime.Today).ok,"sin clave");
    Test(!Suscripcion.Validar("RYS1.abc.def", DateTime.Today).ok,"clave no válida");
    var perfil = Almacen.PerfilesOficiales()[0];
    var json = Path.Combine(temp,"perfil.json");
    Almacen.ExportarPerfil(perfil,json);
    Test(Almacen.ImportarPerfil(json)?.Nombre == perfil.Nombre,"perfil exportado e importado");
    var guid = Driver.GuidQt;
    Test(Driver.Propia("winusb","qt",guid,[guid]),"interfaz propia");
    Test(!Driver.Propia("WINUSB","qt",null,[guid]),"GUID sin marca");
    Test(!Driver.Propia("WINUSB","fotos",guid,[guid]),"interfaz distinta");
    Test(!Driver.Propia("Apple","qt",guid,[guid]),"servicio ajeno");
    foreach (var p in new[] { "publicar/../Ryses.exe", "docs/OBSERVACIONES.md", "publicar/Ryses.dll:otro", "config.json" })
        Rechaza(() => Respaldo.Ruta(temp,p),p);
    var origen = Path.Combine(temp,"origen");
    var destino = Path.Combine(temp,"destino");
    var backups = Path.Combine(temp,"respaldos");
    foreach (var dir in new[]{origen,destino})
    {
        Directory.CreateDirectory(Path.Combine(dir,"publicar"));
        Directory.CreateDirectory(Path.Combine(dir,"engine"));
        File.Copy(typeof(Config).Assembly.Location,Path.Combine(dir,"publicar/Ryses.dll"));
        foreach (var f in new[]{"publicar/Ryses.exe","publicar/Ryses.deps.json","publicar/Ryses.runtimeconfig.json","engine/puente_iphone.py","versiones.json"})
            File.WriteAllText(Path.Combine(dir,f),dir==origen?"nuevo":"base");
    }
    File.WriteAllText(Path.Combine(origen,"engine/video_qt.py"),"nuevo");
    var ver=typeof(Config).Assembly.GetName().Version!.ToString(3);
    using var zip=new MemoryStream();
    ZipFile.CreateFromDirectory(origen,zip);
    zip.Position=0;
    Rechaza(()=>Actualizador.VerificarAsync(zip,info.HuellaPaquete).GetAwaiter().GetResult(),"ZIP alterado");
    zip.Position=0;
    Actualizador.VerificarAsync(zip,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(zip.ToArray()))).GetAwaiter().GetResult();
    Test(true,"SHA-256 correcto");
    var paquete=Actualizador.Extraer(zip,ver);
    Test(File.Exists(Path.Combine(paquete,"publicar/Ryses.dll")),"ZIP correcto");
    Directory.Delete(paquete,true);
    Rechaza(()=>Actualizador.Extraer(zip,"0.0.1"),"versión incorrecta");
    var archivo=Path.Combine(destino,"versiones.json");
    var adicional=Path.Combine(destino,"engine/video_qt.py");
    void Aplicar(string desde,Action<double> avance) => Respaldo.Aplicar(desde,destino,ver,avance,backups);
    Aplicar(origen,_=>{});
    Test(File.ReadAllText(archivo)=="nuevo" && File.Exists(adicional),"actualizar");
    var anterior=Path.Combine(backups,"anterior");
    File.WriteAllText(Path.Combine(origen,"versiones.json"),"siguiente");
    try { Aplicar(origen, v=>{if(v>0.6) throw new IOException("simulado");}); throw new Exception("no falló"); }
    catch(IOException) { Test(File.ReadAllText(archivo)=="nuevo" && File.ReadAllText(Path.Combine(anterior,"versiones.json"))=="base","fallo a mitad y respaldo anterior"); }
    Aplicar(anterior,_=>{});
    Test(File.ReadAllText(archivo)=="base" && !File.Exists(adicional),"volver y retirar archivos nuevos");
    File.WriteAllText(Path.Combine(anterior,"versiones.json"),"alterado");
    Rechaza(()=>Aplicar(anterior,_=>{}),"respaldo alterado");
    Test(File.ReadAllText(archivo)=="base","original intacto");
    if (args.Length>=1)
    {
        using var real=File.OpenRead(args[0]);
        var extraido=Actualizador.Extraer(real,ver);
        Test(File.Exists(Path.Combine(extraido,"publicar/RysesDriver.dll")),"ZIP real del candidato");
        if (args.Length == 2)
        {
            var previo = Path.GetFullPath(args[1]);
            var laboratorio=Path.Combine(temp,"instalacion");
            var copias=Path.Combine(temp,"versiones");
            Directory.CreateDirectory(laboratorio);
            var archivos=Directory.GetFiles(extraido,"*",SearchOption.AllDirectories)
                .Select(f=>Path.GetRelativePath(extraido,f)).ToList();
            foreach (var rel in archivos)
            {
                var original=Respaldo.Ruta(previo,rel);
                var local=Respaldo.Ruta(laboratorio,rel);
                Directory.CreateDirectory(Path.GetDirectoryName(local)!);
                if (File.Exists(original)) File.Copy(original,local);
            }
            bool Coincide(string raiz) => archivos.All(rel=>{
                var a=Respaldo.Ruta(raiz,rel);
                var b=Respaldo.Ruta(laboratorio,rel);
                return File.Exists(a) ? File.Exists(b) && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b)) : !File.Exists(b);
            });
            Respaldo.Comprobar(laboratorio,"0.2.4");
            Respaldo.Aplicar(extraido,laboratorio,ver,_=>{},copias);
            Test(Coincide(extraido),"0.2.4 a 0.2.6, comparación binaria completa del paquete");
            Respaldo.Aplicar(Path.Combine(copias,"anterior"),laboratorio,"0.2.4",_=>{},copias);
            Test(Coincide(previo),"0.2.6 a 0.2.4, comparación binaria completa del paquete");
        }
        Directory.Delete(extraido,true);
    }
    Console.WriteLine($"Total {n}");
}
finally { Directory.Delete(temp,true); }
