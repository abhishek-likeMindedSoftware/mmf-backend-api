using System.Text.Json;

namespace MyMassFuture.Application.Tests.Profiles;

/// <summary>
/// Reads a case file from Documents/docs/mymassfuture: the JSON fixtures that the C# and TypeScript test suites both run,
/// so the API and the front ends agree.
/// </summary>
internal static class SharedCaseFile
{
    /// <summary>The root element of the file (cloned, so it outlives the document).</summary>
    public static JsonElement Load(string fileName)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Find(fileName)));
        return document.RootElement.Clone();
    }

    /// <summary>The <c>cases</c> array by case name.</summary>
    public static Dictionary<string, JsonElement> Cases(string fileName) =>
        Load(fileName).GetProperty("cases").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!, c => c);

    public static TheoryData<string> CaseNames(string fileName)
    {
        var data = new TheoryData<string>();
        foreach (var name in Cases(fileName).Keys)
        {
            data.Add(name);
        }

        return data;
    }

    private static string Find(string fileName)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "Documents", "docs", "mymassfuture", fileName);
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException($"{fileName} was not found above {AppContext.BaseDirectory}.");
    }
}
