using System.Reflection;

namespace WslSquad.Presentation;

public static class AppVersionResolver
{
    public static string Resolve(string? installedVersion = null, Assembly? assembly = null)
    {
        if (!string.IsNullOrWhiteSpace(installedVersion))
        {
            return Normalize(installedVersion);
        }

        Assembly target = assembly ?? typeof(AppVersionResolver).Assembly;
        string? infoVersion = target
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(infoVersion))
        {
            int metadataIndex = infoVersion.IndexOf('+', StringComparison.Ordinal);
            string trimmed = metadataIndex >= 0 ? infoVersion[..metadataIndex] : infoVersion;

            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                return Normalize(trimmed);
            }
        }

        Version? assemblyVersion = target.GetName().Version;

        return assemblyVersion is not null
            ? $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}"
            : "0.1.0";
    }

    private static string Normalize(string value)
    {
        return value.Trim().TrimStart('v', 'V');
    }
}
