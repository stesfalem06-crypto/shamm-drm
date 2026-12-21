using Watermark.Core;

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    PrintHelp();
    return 0;
}

try
{
    return args[0] switch
    {
        "genkey" => GenKey(args),
        "mark" => Mark(args),
        "read" => Read(args),
        _ => Fail("Unknown command. Use --help.")
    };
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

static int GenKey(string[] args)
{
    var output = GetOption(args, "--out") ?? "watermark.key";
    var key = MarkCrypto.GenerateKey();
    File.WriteAllBytes(output, key);
    Console.WriteLine($"Wrote key {output}");
    Console.WriteLine($"Fingerprint {MarkCrypto.Fingerprint(key)}");
    return 0;
}

static int Mark(string[] args)
{
    var keyPath = Require(args, "--key");
    var shop = Require(args, "--shop");
    var input = Require(args, "--in");
    var output = Require(args, "--out");
    var key = LoadKey(keyPath);
    var engine = new MarkEngine(key);
    engine.MarkOne(input, output, shop);
    Console.WriteLine($"Marked {output} for {shop}");
    return 0;
}

static int Read(string[] args)
{
    var keyPath = Require(args, "--key");
    var input = Require(args, "--in");
    var key = LoadKey(keyPath);
    var result = ContainerMarker.Read(input, key);
    Console.WriteLine(MarkLog.StatusLabel(result.Status));
    Console.WriteLine(result.Message);
    if (result.Payload is not null)
    {
        Console.WriteLine("Shop: " + result.Payload.Shop);
        Console.WriteLine("Movie: " + result.Payload.Movie);
        Console.WriteLine("MarkedAtUtc: " + result.Payload.MarkedAtUtc);
        Console.WriteLine("Container: " + result.Payload.Container);
    }
    return result.Status == ReadStatus.Found ? 0 : 2;
}

static byte[] LoadKey(string path)
{
    var key = File.ReadAllBytes(path);
    if (key.Length != MarkCrypto.KeySize)
        throw new InvalidDataException("Key file must contain exactly 32 bytes.");
    return key;
}

static string Require(string[] args, string name) =>
    GetOption(args, name) ?? throw new ArgumentException($"Missing {name}");

static string? GetOption(string[] args, string name)
{
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (args[i] == name)
            return args[i + 1];
    }
    return null;
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

static void PrintHelp()
{
    Console.WriteLine("Shamm Watermark CLI");
    Console.WriteLine("  genkey --out watermark.key");
    Console.WriteLine("  mark --key watermark.key --shop \"Shop Name\" --in movie.mp4 --out marked.mp4");
    Console.WriteLine("  read --key watermark.key --in marked.mp4");
}
