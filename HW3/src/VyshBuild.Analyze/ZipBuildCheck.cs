using System.IO.Compression;
using VyshBuild.Contracts;

namespace VyshBuild.Analyze;

internal static class ZipBuildCheck
{
    public static BuildReport Check(Stream file)
    {
        try
        {
            using var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            var hasProject = false;
            var hasSource = false;

            foreach (var entry in archive.Entries)
            {
                if (entry.Length == 0)
                {
                    continue;
                }

                hasProject |= entry.Name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);
                hasSource |= entry.Name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
                if (hasProject && hasSource)
                {
                    break;
                }
            }

            var success = hasProject && hasSource;
            return new BuildReport(success ? "passed" : "failed", success,
            [
                hasProject ? "Найден непустой файл проекта .csproj." : "В архиве отсутствует непустой файл .csproj.",
                hasSource ? "Найден непустой исходный файл .cs." : "В архиве отсутствует непустой исходный файл .cs."
            ]);
        }
        catch (InvalidDataException)
        {
            return new BuildReport("failed", false, ["Файл пустой или не является читаемым ZIP-архивом."]);
        }
    }
}
