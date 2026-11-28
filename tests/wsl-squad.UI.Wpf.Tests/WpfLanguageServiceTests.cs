using System.IO;

using FluentAssertions;

using WslSquad.Presentation.Localization;
using WslSquad.UI.Wpf.Services;

namespace WslSquad.UI.Wpf.Tests;

[Collection("Localizer state")]
public sealed class WpfLanguageServiceTests : IDisposable
{
    private const string _spanishCatalog = """
        {
          "code": "es",
          "displayName": "Español",
          "strings": {
            "AppTitle": "WSL SQUAD ES"
          }
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wsl-squad-wpf-lang-{Guid.NewGuid():N}");

    [Fact]
    public void LanguageCodeFor_and_LanguageFileFor_handle_catalogs()
    {
        Directory.CreateDirectory(_root);
        string catalogPath = Path.Combine(_root, "spanish.json");
        File.WriteAllText(catalogPath, _spanishCatalog);

        WpfLanguageService service = new(_root);

        service.LanguageCodeFor(catalogPath).Should().Be("es");
        service.LanguageFileFor("es").Should().Be("es.json");
    }

    [Fact]
    public void UploadLanguage_export_and_delete_manage_catalog_files()
    {
        Directory.CreateDirectory(_root);
        string source = Path.Combine(_root, "spanish.json");
        string badSource = Path.Combine(_root, "bad.json");
        string exported = Path.Combine(_root, "exported-es.json");
        File.WriteAllText(source, _spanishCatalog);
        File.WriteAllText(badSource, "{not-json");

        WpfLanguageService service = new(_root);

        Action uploadBad = () => service.UploadLanguage(badSource);
        uploadBad.Should().Throw<InvalidOperationException>();

        string code = service.UploadLanguage(source);
        code.Should().Be("es");
        File.Exists(Path.Combine(_root, "languages", "es.json")).Should().BeTrue();
        Localizer.Instance.Languages.Should().Contain(lang => lang.Code == "es");

        service.ExportLanguage("es", exported);
        File.Exists(exported).Should().BeTrue();

        service.DeleteLanguage("es");
        File.Exists(Path.Combine(_root, "languages", "es.json")).Should().BeFalse();
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        Localizer.Instance.LoadLanguages(Path.Combine(_root, "languages"));
        Localizer.Instance.SetLanguage(Localizer.English);
    }
}
