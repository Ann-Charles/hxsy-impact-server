namespace Impact.Service.Hosting;

internal sealed record ServiceHostCommandLine(string ConfigurationFile, bool ValidateOnly)
{
    internal static ServiceHostCommandLine Parse(string[] args)
    {
        string? configuration = null;
        bool validate = false;
        for (var index = 0; index < args.Length; index++)
        {
            if (args[index] == "--config" && configuration is null && index + 1 < args.Length)
                configuration = args[++index];
            else if (args[index] == "--validate-config" && !validate) validate = true;
            else throw new InvalidDataException("Usage: --config <ignored .local.json> [--validate-config].");
        }
        if (string.IsNullOrWhiteSpace(configuration))
            throw new InvalidDataException("An explicit service configuration is required.");
        return new(configuration, validate);
    }
}
