using System.Runtime.InteropServices;

namespace AdaAstgen.Parsing.TreeSitter;

/// <summary>
/// Loads the tree-sitter-ada grammar compiled by ada-astgen/native/build_native.py. The library is
/// loaded by absolute path from runtimes/&lt;rid&gt;/native/, so lookup is explicit and a missing or
/// broken library fails loudly with every probed path in the message. Probed, in order:
/// the application folder (normal builds and tests), then the host's native search folders, which
/// in a single-file publish include the folder its bundled native libraries are extracted to.
/// </summary>
internal static class NativeAdaGrammar
{
    private const string EntryPoint = "tree_sitter_ada";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr LanguageFactory();

    private static readonly Lazy<IntPtr> LanguagePointer = new(LoadLanguagePointer, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Pointer to the static TSLanguage; valid for the life of the process.</summary>
    public static IntPtr Language => LanguagePointer.Value;

    /// <summary>Candidate library paths, most specific first.</summary>
    public static IReadOnlyList<string> CandidatePaths()
    {
        var relative = Path.Combine("runtimes", RuntimeId(), "native", LibraryFileName());
        var folders = new List<string> { AppContext.BaseDirectory };
        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string searchDirectories)
        {
            folders.AddRange(searchDirectories.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        }

        return folders
            .SelectMany(folder => new[] { Path.Combine(folder, relative), Path.Combine(folder, LibraryFileName()) })
            .Select(Path.GetFullPath)
            .Distinct(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IntPtr LoadLanguagePointer()
    {
        var candidates = CandidatePaths();
        var path = candidates.FirstOrDefault(File.Exists)
            ?? throw new DllNotFoundException(
                $"tree-sitter-ada native library not found. Looked in:\n  {string.Join("\n  ", candidates)}\n" +
                "Libraries are committed for win/linux/osx on x64 and arm64; for another platform build one with ada-astgen/native/build_native.py.");

        var handle = NativeLibrary.Load(path);
        var factory = Marshal.GetDelegateForFunctionPointer<LanguageFactory>(NativeLibrary.GetExport(handle, EntryPoint));
        var language = factory();
        if (language == IntPtr.Zero)
        {
            throw new InvalidOperationException($"{EntryPoint}() in '{path}' returned a null language.");
        }
        return language;
    }

    private static string LibraryFileName()
    {
        if (OperatingSystem.IsWindows()) return "tree-sitter-ada.dll";
        if (OperatingSystem.IsMacOS()) return "libtree-sitter-ada.dylib";
        if (OperatingSystem.IsLinux()) return "libtree-sitter-ada.so";
        throw new PlatformNotSupportedException("tree-sitter-ada is built for Windows, Linux and macOS only.");
    }

    private static string RuntimeId()
    {
        var os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        return $"{os}-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}";
    }
}
