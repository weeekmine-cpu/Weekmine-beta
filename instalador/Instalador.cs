using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WeekMineInstaller;

public record Item(string Id, string Url, string Sha256, string Destino, string[] Perfis, string[] Depende, string[] Conflita);
public record Registro(string Perfil, DateTime Data, Item[] Itens);

public static class Instalador
{
    public const string Mc = "1.21.11", Loader = "0.20.1";
    public const string CatalogoUrl = "https://weekmine-beta.vercel.app/catalogo.json";
    const string Meta = "https://meta.fabricmc.net";

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    static readonly HttpClient Http = CriarHttp();

    static HttpClient CriarHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(60) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("weekmine-installer/0.3 (https://weekmine-beta.vercel.app)");
        return h;
    }

    static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string Minecraft => Path.Combine(AppData, ".minecraft");
    public static string Instancia => Path.Combine(AppData, ".weekmine");

    // Catálogo online; se falhar, usa o que veio dentro do .exe
    public static async Task<(List<Item> Itens, bool Online)> CarregarCatalogo()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var texto = await Http.GetStringAsync(CatalogoUrl, cts.Token);
            var lista = JsonSerializer.Deserialize<List<Item>>(texto, Json);
            if (lista is { Count: > 0 }) return (lista, true);
        }
        catch { }
        using var s = typeof(Instalador).Assembly.GetManifestResourceStream("catalogo.json")!;
        return (JsonSerializer.Deserialize<List<Item>>(s, Json)!, false);
    }

    public static string? Problema()
    {
        if (!Directory.Exists(Minecraft) || !PerfisLauncher().Any())
            return "Abra o Minecraft Launcher oficial pelo menos uma vez antes de instalar.";
        if (Process.GetProcessesByName("MinecraftLauncher").Length + Process.GetProcessesByName("Minecraft").Length > 0)
            return "Feche o Minecraft Launcher e tente de novo.";
        return null;
    }

    static IEnumerable<string> PerfisLauncher() =>
        new[] { "launcher_profiles.json", "launcher_profiles_microsoft_store.json" }
            .Select(n => Path.Combine(Minecraft, n)).Where(File.Exists);

    public static async Task Instalar(List<Item> catalogo, string perfil, IProgress<(int Pct, string Msg)> prog)
    {
        var itens = catalogo.ToDictionary(i => i.Id);
        var escolha = new Dictionary<string, Item>();
        void Adicionar(string id)
        {
            if (!itens.TryGetValue(id, out var i)) throw new Exception($"Item inexistente no catálogo: {id}");
            if (escolha.TryAdd(id, i)) foreach (var d in i.Depende) Adicionar(d);
        }
        foreach (var i in itens.Values.Where(i => i.Perfis.Contains(perfil))) Adicionar(i.Id);
        if (escolha.Count == 0) throw new Exception($"Perfil inexistente: {perfil}");
        foreach (var i in escolha.Values)
            foreach (var c in i.Conflita)
                if (escolha.ContainsKey(c)) throw new Exception($"Conflito: {i.Id} x {c}");

        var temp = Path.Combine(Path.GetTempPath(), "weekmine-" + Guid.NewGuid().ToString("N"));
        try
        {
            // 1. Baixa e confere tudo antes de mexer em qualquer coisa
            var n = 0;
            foreach (var i in escolha.Values)
            {
                prog.Report((n * 85 / escolha.Count, $"Baixando {i.Id}..."));
                var bytes = await Http.GetByteArrayAsync(i.Url);
                if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(i.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"O arquivo de {i.Id} veio diferente do esperado (SHA-256). Nada foi instalado.");
                var pasta = Directory.CreateDirectory(Path.Combine(temp, i.Destino)).FullName;
                await File.WriteAllBytesAsync(Path.Combine(pasta, NomeArquivo(i)), bytes);
                n++;
            }
            prog.Report((88, "Baixando o Fabric..."));
            var versao = $"fabric-loader-{Loader}-{Mc}";
            var fabric = await Http.GetStringAsync($"{Meta}/v2/versions/loader/{Mc}/{Loader}/profile/json");
            var perfis = PerfisLauncher().Select(p => (p, doc: JsonNode.Parse(File.ReadAllText(p))!)).ToList();

            // 2. Troca só o que a instalação anterior colocou; mundos e configs ficam
            prog.Report((92, "Instalando..."));
            Directory.CreateDirectory(Instancia);
            var registro = Path.Combine(Instancia, "instalacao.json");
            if (File.Exists(registro))
                foreach (var i in JsonSerializer.Deserialize<Registro>(File.ReadAllText(registro), Json)!.Itens)
                {
                    var velho = Path.Combine(Instancia, i.Destino, NomeArquivo(i));
                    if (File.Exists(velho)) File.Delete(velho);
                }
            foreach (var arq in Directory.GetFiles(temp, "*", SearchOption.AllDirectories))
            {
                var alvo = Path.Combine(Instancia, Path.GetRelativePath(temp, arq));
                Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
                File.Copy(arq, alvo, true);
            }
            Ativar(escolha.Values);
            File.WriteAllText(registro, JsonSerializer.Serialize(new Registro(perfil, DateTime.Now, [.. escolha.Values]), Json));

            // 3. Fabric e perfil no launcher (com cópia de segurança)
            prog.Report((96, "Criando o perfil no launcher..."));
            var dirVersao = Directory.CreateDirectory(Path.Combine(Minecraft, "versions", versao)).FullName;
            File.WriteAllText(Path.Combine(dirVersao, versao + ".json"), fabric);
            var jar = Path.Combine(dirVersao, versao + ".jar");
            if (!File.Exists(jar)) File.WriteAllBytes(jar, []);
            foreach (var (caminho, doc) in perfis)
            {
                File.Copy(caminho, $"{caminho}.{DateTime.Now:yyyyMMdd-HHmmss}.bak", true);
                var agora = DateTime.UtcNow.ToString("o");
                doc["profiles"] ??= new JsonObject();
                doc["profiles"]!["weekmine"] = new JsonObject
                {
                    ["name"] = "WeekMine", ["type"] = "custom", ["icon"] = "Crafting_Table",
                    ["created"] = agora, ["lastUsed"] = agora,
                    ["lastVersionId"] = versao, ["gameDir"] = Instancia
                };
                File.WriteAllText(caminho, doc.ToJsonString(Json));
            }
            prog.Report((100, "Pronto!"));
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }

    public static string NomeArquivo(Item i) => Path.GetFileName(Uri.UnescapeDataString(i.Url));

    // Liga os resource packs (options.txt) e o shader (Iris) do perfil
    static void Ativar(IEnumerable<Item> itens)
    {
        var packs = itens.Where(i => i.Destino == "resourcepacks").Select(i => "file/" + NomeArquivo(i)).ToList();
        if (packs.Count > 0)
        {
            var opcoes = Path.Combine(Instancia, "options.txt");
            var linhas = File.Exists(opcoes) ? File.ReadAllLines(opcoes).ToList() : [];
            var idx = linhas.FindIndex(l => l.StartsWith("resourcePacks:"));
            var atuais = idx >= 0 ? JsonSerializer.Deserialize<List<string>>(linhas[idx]["resourcePacks:".Length..]) ?? [] : ["vanilla"];
            atuais.AddRange(packs.Where(p => !atuais.Contains(p)));
            var linha = "resourcePacks:" + JsonSerializer.Serialize(atuais, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            if (idx >= 0) linhas[idx] = linha; else linhas.Add(linha);
            File.WriteAllLines(opcoes, linhas);
        }
        var shader = itens.FirstOrDefault(i => i.Destino == "shaderpacks");
        var iris = Path.Combine(Instancia, "config", "iris.properties");
        if (shader != null && !File.Exists(iris))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(iris)!);
            File.WriteAllLines(iris, ["enableShaders=true", "shaderPack=" + NomeArquivo(shader)]);
        }
    }
}
