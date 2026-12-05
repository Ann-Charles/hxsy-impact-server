using System.Globalization;
using System.Text.Json;

namespace Impact.CaptureKeySearch;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args is ["--self-test"])
            {
                SelfTests.Run();
                return 0;
            }
            if (args.Length == 0 || args is ["--help"] or ["-h"])
            {
                Console.WriteLine("Usage: Impact.CaptureKeySearch input.json output.json [--start n --count n --workers n]");
                Console.WriteLine("       Impact.CaptureKeySearch --self-test");
                Console.WriteLine("Paths are repository-relative or absolute files inside work; existing outputs are not overwritten.");
                Console.WriteLine("Input: targetKeystreamHex (2..32 bytes), optional skipKeystreamBytes (0..64, default 0).");
                Console.WriteLine("Short matches are candidates only; validate them against multiple complete frames.");
                return args.Length == 0 ? 2 : 0;
            }
            if (args.Length < 2 || (args.Length - 2) % 2 != 0)
                throw new ArgumentException("Expected input, output and optional named numeric arguments.");

            uint start = 0;
            uint? count = null;
            int workers = Math.Max(1, Environment.ProcessorCount);
            var options = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 2; index < args.Length; index += 2)
            {
                if (!options.Add(args[index]))
                    throw new ArgumentException("An option was supplied more than once.");
                uint value = ParseUnsigned(args[index + 1]);
                switch (args[index])
                {
                    case "--start": start = value; break;
                    case "--count": count = value; break;
                    case "--workers" when value is > 0 and <= 1024: workers = (int)value; break;
                    default: throw new ArgumentException("Unknown option or invalid worker count (1..1024).");
                }
            }
            if (start >= Rc4SeedSearch.SeedSpace)
                throw new ArgumentException("Start must be in 0..16777215.");
            uint searchCount = count ?? Rc4SeedSearch.SeedSpace - start;
            if (searchCount == 0 || (ulong)start + searchCount > Rc4SeedSearch.SeedSpace)
                throw new ArgumentException("Count must be positive and the interval must remain below 16777216.");

            string repository = WorkspacePaths.FindRepository();
            string input = WorkspacePaths.ResolveWorkFile(repository, args[0], true);
            string output = WorkspacePaths.ResolveWorkFile(repository, args[1], false);
            if (WorkspacePaths.Same(input, output) || File.Exists(output))
                throw new ArgumentException("Output must be a new file different from input.");

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(input));
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("targetKeystreamHex", out JsonElement targetElement)
                || targetElement.ValueKind != JsonValueKind.String)
                throw new ArgumentException("Input needs a string targetKeystreamHex property.");
            string hex = targetElement.GetString()!.Trim();
            if (hex.Length is < 4 or > 64 || hex.Length % 2 != 0)
                throw new ArgumentException("targetKeystreamHex must encode 2..32 bytes without separators.");
            byte[] target;
            try { target = Convert.FromHexString(hex); }
            catch (FormatException) { throw new ArgumentException("targetKeystreamHex is not hexadecimal."); }
            int skip = 0;
            if (document.RootElement.TryGetProperty("skipKeystreamBytes", out JsonElement skipElement)
                && (!skipElement.TryGetInt32(out skip) || skip is < 0 or > 64))
                throw new ArgumentException("skipKeystreamBytes must be an integer in 0..64.");

            Console.WriteLine($"Searching {searchCount:N0} seeds with {Math.Min((uint)workers, searchCount)} partitions.");
            if (target.Length < 4)
                Console.WriteLine("Short matches are candidates only; validate them against multiple complete frames.");
            SearchResult result = Rc4SeedSearch.Search(target, skip, start, searchCount, workers);
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            WorkspacePaths.ResolveWorkFile(repository, output, false);
            using (var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, result, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    WriteIndented = true
                });
            Console.WriteLine($"Completed in {result.ElapsedSeconds:F3}s; {result.Candidates.Length} candidate(s) saved to {output}.");
            return 0;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException
            or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }

    private static uint ParseUnsigned(string text)
    {
        bool hexadecimal = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        if (!uint.TryParse(hexadecimal ? text[2..] : text,
                hexadecimal ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
                CultureInfo.InvariantCulture, out uint result))
            throw new ArgumentException("Options must use unsigned decimal integers or 0x-prefixed hexadecimal.");
        return result;
    }
}
