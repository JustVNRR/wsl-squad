using FluentAssertions;

using WslSquad.Core.Dtos;
using WslSquad.Core.Services;
using WslSquad.UI.Cli.Composition;

namespace WslSquad.UI.Cli.Tests;

[Collection("Console state")]
public sealed class CliCompositionTests
{
    [Fact]
    public void Unknown_command_returns_exit_code_1_and_prints_usage()
    {
        CliComposition composition = new(new StubInstanceService(), new StubFleetService(), new StubPackCatalogService());
        TextWriter originalOut = Console.Out;
        TextReader originalIn = Console.In;

        try
        {
            using StringWriter output = new();
            using StringReader input = new(string.Empty);
            Console.SetOut(output);
            Console.SetIn(input);

            int code = composition.Run("nonexistent-command", null);

            code.Should().Be(1);
            output.ToString().Should().Contain("nonexistent-command");
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetIn(originalIn);
        }
    }

    [Fact]
    public void Restart_command_dispatches_and_returns_expected_exit_code()
    {
        StubInstanceService instances = new();
        CliComposition composition = new(instances, new StubFleetService(), new StubPackCatalogService());
        TextWriter originalOut = Console.Out;
        TextReader originalIn = Console.In;

        try
        {
            using StringWriter output = new();
            using StringReader input = new("y\ny\n");
            Console.SetOut(output);
            Console.SetIn(input);

            int ok = composition.Run("restart", "alpha");
            ok.Should().Be(0);
            instances.LastRestarted.Should().Be("alpha");

            instances.ThrowOnRestart = new InvalidOperationException("wsl failed");
            int failed = composition.Run("restart", "alpha");
            failed.Should().Be(1);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetIn(originalIn);
        }
    }

    [Fact]
    public void Shell_and_wslconfig_commands_dispatch_to_underlying_services()
    {
        StubInstanceService instances = new();
        StubFleetService fleet = new();
        CliComposition composition = new(instances, fleet, new StubPackCatalogService());
        TextWriter originalOut = Console.Out;
        TextReader originalIn = Console.In;

        try
        {
            using StringWriter output = new();
            using StringReader input = new(string.Empty);
            Console.SetOut(output);
            Console.SetIn(input);

            composition.Run("shell", "beta").Should().Be(0);
            instances.LastOpened.Should().Be("beta");

            composition.Run("wslconfig", null).Should().Be(0);
            fleet.WslConfigCalls.Should().Be(1);

            fleet.ThrowOnWslConfig = new InvalidOperationException("editor missing");
            composition.Run("wslconfig", null).Should().Be(1);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetIn(originalIn);
        }
    }

    [Theory]
    [InlineData("version")]
    [InlineData("--version")]
    [InlineData("-v")]
    public void Version_commands_return_zero_and_print_app_version(string command)
    {
        CliComposition composition = new(new StubInstanceService(), new StubFleetService(), new StubPackCatalogService());
        TextWriter originalOut = Console.Out;
        TextReader originalIn = Console.In;

        try
        {
            using StringWriter output = new();
            using StringReader input = new(string.Empty);
            Console.SetOut(output);
            Console.SetIn(input);

            int code = composition.Run(command, null);

            code.Should().Be(0);
            output.ToString().Should().Contain("WSL Squad v");
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetIn(originalIn);
        }
    }

    private sealed class StubInstanceService : IInstanceService
    {
        public string? LastRestarted { get; private set; }

        public string? LastOpened { get; private set; }

        public Exception? ThrowOnRestart { get; set; }

        public IReadOnlyList<WslIndexDto> GetAll()
        {
            return
            [
                new WslIndexDto { Name = "alpha" },
                new WslIndexDto { Name = "beta" },
            ];
        }

        public IReadOnlyList<WslOrphanDto> GetOrphans()
        {
            return [];
        }

        public IReadOnlyList<string> GetRunningNames()
        {
            return [];
        }

        public IReadOnlyList<WslBuildSourceDto> GetRecipes()
        {
            return [];
        }

        public string? GetSavedRecipeImage(string recipeName)
        {
            return null;
        }

        public void DeleteSavedRecipeImage(string recipeName)
        {
        }

        public WslBuildSourceDto CreateRecipe(NewRecipeDto dto)
        {
            return new WslBuildSourceDto();
        }

        public WslBuildSourceDto DuplicateRecipe(DuplicateRecipeDto dto)
        {
            return new WslBuildSourceDto();
        }

        public void OpenInEditor(string path)
        {
        }

        public RegisterDockerResponseDto RegisterDocker(RegisterDockerDto dto)
        {
            return new RegisterDockerResponseDto();
        }

        public UnregisterDockerResponseDto UnregisterDocker(UnregisterDockerDto dto)
        {
            return new UnregisterDockerResponseDto();
        }

        public void DeleteRecipe(string path)
        {
        }

        public BuildResponseDto Build(BuildDto dto)
        {
            return new BuildResponseDto();
        }

        public OpenResponseDto Open(string instanceName)
        {
            LastOpened = instanceName;

            return new OpenResponseDto { InstanceName = instanceName, Profile = true };
        }

        public RestartResponseDto Restart(string instanceName)
        {
            if (ThrowOnRestart is not null)
            {
                throw ThrowOnRestart;
            }

            LastRestarted = instanceName;

            return new RestartResponseDto { InstanceName = instanceName };
        }

        public void Remove(RemoveDto dto)
        {
        }

        public CompactResponseDto Compact(CompactDto dto)
        {
            return new CompactResponseDto();
        }

        public IReadOnlyList<string> GetFonts()
        {
            return [];
        }

        public IReadOnlyList<WslIconPairDto> GetIconPairs()
        {
            return [];
        }

        public GetAppearanceResponseDto GetAppearance(string instanceName)
        {
            return new GetAppearanceResponseDto();
        }

        public SetAppearanceResponseDto SetAppearance(SetAppearanceDto dto)
        {
            return new SetAppearanceResponseDto();
        }

        public IReadOnlyList<WslColorSchemeDto> GetColorSchemes()
        {
            return [];
        }

        public void OpenPackManager(string instanceName)
        {
        }

        public ArchiveResponseDto Archive(ArchiveDto dto)
        {
            return new ArchiveResponseDto();
        }

        public RestoreResponseDto Restore(RestoreDto dto)
        {
            return new RestoreResponseDto();
        }

        public DeleteArchiveResponseDto DeleteArchive(string archive)
        {
            return new DeleteArchiveResponseDto();
        }

        public DuplicateResponseDto Duplicate(DuplicateDto dto)
        {
            return new DuplicateResponseDto();
        }
    }

    private sealed class StubFleetService : IFleetService
    {
        public int WslConfigCalls { get; private set; }

        public Exception? ThrowOnWslConfig { get; set; }

        public string GetRoot()
        {
            return "/fleet";
        }

        public string SetRoot(string target)
        {
            return target;
        }

        public IReadOnlyList<string> GetFleet()
        {
            return ["alpha", "beta"];
        }

        public WslConfigResponseDto WslConfig()
        {
            if (ThrowOnWslConfig is not null)
            {
                throw ThrowOnWslConfig;
            }

            WslConfigCalls++;

            return new WslConfigResponseDto { Path = "/home/.wslconfig" };
        }

        public MigrateResponseDto Migrate(string target)
        {
            return new MigrateResponseDto();
        }
    }

    private sealed class StubPackCatalogService : IPackCatalogService
    {
        public IReadOnlyList<WslPackDto> GetAllPacks()
        {
            return [];
        }

        public string CreatePack(CreatePackDto dto)
        {
            return string.Empty;
        }

        public void DeletePack(string packName)
        {
        }

        public void OpenPackFolder(string packName)
        {
        }
    }
}
