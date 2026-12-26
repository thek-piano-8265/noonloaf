#if __WASM__
using System.Runtime.InteropServices.JavaScript;
#endif

namespace Noonloaf;

/// <summary>Where this copy of the app lives on the web, if it does.</summary>
public static partial class Link
{
#if __WASM__
    [JSImport("globalThis.noonloaf.address")]
    private static partial string Address();

    [JSImport("globalThis.noonloaf.query")]
    private static partial string Query();

    public static string? Incoming => Query();
    public static string For(string code) => $"{Address()}?room={code}";
#else
    public static string? Incoming => Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(a => a.Contains("NL1-", StringComparison.Ordinal));
    public static string For(string code) => code;
#endif
}
