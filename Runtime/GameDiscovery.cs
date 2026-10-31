using TheSimpsonsGame.Boot.IO;

namespace TheSimpsonsGame.Boot.Runtime;

public class DiscoveredGame
{
    public int Index { get; set; }
    public string Platform { get; set; } = "PS3"; // "PS3" or "XBOX360"
    public string Title { get; set; } = string.Empty;
    public string TitleId { get; set; } = string.Empty;
    public string RegionTag { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;

    public string RootDirectory { get; set; } = string.Empty;
    public string UsrDir { get; set; } = string.Empty;
    public string? EbootPath { get; set; }
    public string? GameflowPath { get; set; }
    public int ArchiveCount { get; set; }
    public XexFile? Xex { get; set; }

    public override string ToString()
    {
        string archives = ArchiveCount > 0 ? $"{ArchiveCount} .str archives" : "loose assets";
        string flow = GameflowPath != null ? "Gameflow: Yes" : "Gameflow: No";
        string binaryLabel = Platform == "XBOX360" ? "XEX" : "USRDIR";
        return $"[{Index}] [{Platform}] {Title} [{TitleId}] ({RegionTag}) v{Version}\n" +
               $"    Root:   {RootDirectory}\n" +
               $"    {binaryLabel}: {UsrDir} ({archives}, {flow})";
    }
}

public class GameDiscoveryService
{
    public static string FindSourceRoot(string startDir)
    {
        string? current = Path.GetFullPath(startDir);
        while (current != null)
        {
            string ps3Candidate = Path.Combine(current, "Source", "PS3");
            string xboxCandidate = Path.Combine(current, "Source", "XBOX360");
            if (Directory.Exists(ps3Candidate) || Directory.Exists(xboxCandidate))
            {
                return Path.Combine(current, "Source");
            }
            current = Directory.GetParent(current)?.FullName;
        }

        if (Directory.Exists(@"Source")) return Path.GetFullPath(@"Source");
        if (Directory.Exists(@"..\..\Source")) return Path.GetFullPath(@"..\..\Source");

        return startDir;
    }

    public static List<DiscoveredGame> DiscoverAllGames(string sourceRoot)
    {
        var games = new List<DiscoveredGame>();
        int index = 1;

        // 1. Discover PS3 Games
        string ps3Root = Path.Combine(sourceRoot, "PS3");
        if (Directory.Exists(ps3Root))
        {
            var ps3Games = DiscoverPs3Games(ps3Root, ref index);
            games.AddRange(ps3Games);
        }

        // 2. Discover Xbox 360 Games
        string xboxRoot = Path.Combine(sourceRoot, "XBOX360");
        if (Directory.Exists(xboxRoot))
        {
            var xboxGames = DiscoverXboxGames(xboxRoot, ref index);
            games.AddRange(xboxGames);
        }

        return games;
    }

    private static List<DiscoveredGame> DiscoverPs3Games(string sourcePs3Path, ref int index)
    {
        var games = new List<DiscoveredGame>();

        var sfoFiles = Directory.GetFiles(sourcePs3Path, "PARAM.SFO", SearchOption.AllDirectories);
        foreach (var sfoPath in sfoFiles)
        {
            var sfo = ParamSfo.Load(sfoPath);
            if (sfo == null) continue;

            string? gameRoot = Path.GetDirectoryName(sfoPath);
            if (gameRoot == null) continue;

            string region = "PS3";
            string relPath = Path.GetRelativePath(sourcePs3Path, sfoPath).ToUpperInvariant();
            if (relPath.Contains("DEMO")) region = "DEMO";
            else if (relPath.Contains("EU")) region = "EU Retail";
            else if (relPath.Contains("US")) region = "US Retail";
            else if (relPath.Contains("REA")) region = "REA";

            var candidateUsrDirs = new List<string>();
            string extractedUsrDir = Path.Combine(gameRoot, "-USRDIR---");
            string standardUsrDir = Path.Combine(gameRoot, "USRDIR");

            if (Directory.Exists(extractedUsrDir)) candidateUsrDirs.Add(extractedUsrDir);
            if (Directory.Exists(standardUsrDir)) candidateUsrDirs.Add(standardUsrDir);

            if (candidateUsrDirs.Count == 0)
            {
                var dirs = Directory.GetDirectories(gameRoot, "*USRDIR*", SearchOption.AllDirectories);
                candidateUsrDirs.AddRange(dirs);
            }

            string chosenUsrDir = candidateUsrDirs.FirstOrDefault() ?? gameRoot;
            int maxArchives = -1;

            foreach (var u in candidateUsrDirs)
            {
                int strCount = Directory.GetFiles(u, "*.str", SearchOption.AllDirectories).Length;
                bool hasFlow = File.Exists(Path.Combine(u, "simpsons_gameflow.lua"));
                int score = strCount + (hasFlow ? 1000 : 0);
                if (score > maxArchives)
                {
                    maxArchives = score;
                    chosenUsrDir = u;
                }
            }

            string? ebootPath = null;
            string[] ebootNames = new[] { "EBOOT.BIN", "EBOOT.elf", "DEMO_EBOOT.elf" };
            foreach (var eb in ebootNames)
            {
                string candidate = Path.Combine(chosenUsrDir, eb);
                if (File.Exists(candidate)) { ebootPath = candidate; break; }
                candidate = Path.Combine(gameRoot, eb);
                if (File.Exists(candidate)) { ebootPath = candidate; break; }
            }

            string? gameflowPath = null;
            string gfCandidate = Path.Combine(chosenUsrDir, "simpsons_gameflow.lua");
            if (File.Exists(gfCandidate))
            {
                gameflowPath = gfCandidate;
            }
            else
            {
                var gfs = Directory.GetFiles(chosenUsrDir, "simpsons_gameflow.lua", SearchOption.AllDirectories);
                if (gfs.Length > 0) gameflowPath = gfs[0];
            }

            int archiveCount = Directory.GetFiles(chosenUsrDir, "*.str", SearchOption.AllDirectories).Length;

            games.Add(new DiscoveredGame
            {
                Index = index++,
                Platform = "PS3",
                Title = sfo.Title,
                TitleId = sfo.TitleId,
                RegionTag = region,
                Version = sfo.Version,
                Category = sfo.Category,
                RootDirectory = gameRoot,
                UsrDir = chosenUsrDir,
                EbootPath = ebootPath,
                GameflowPath = gameflowPath,
                ArchiveCount = archiveCount
            });
        }

        // Also check REA source directory if not already covered
        string reaSource = Path.Combine(sourcePs3Path, "REA", "source");
        if (Directory.Exists(reaSource) && !games.Any(g => g.UsrDir.Equals(reaSource, StringComparison.OrdinalIgnoreCase)))
        {
            string gf = Path.Combine(reaSource, "simpsons_gameflow.lua");
            if (File.Exists(gf))
            {
                games.Add(new DiscoveredGame
                {
                    Index = index++,
                    Platform = "PS3",
                    Title = "The Simpsons Game (REA Development Source)",
                    TitleId = "REA_SRC",
                    RegionTag = "REA Source",
                    Version = "01.00",
                    Category = "DEV",
                    RootDirectory = Path.Combine(sourcePs3Path, "REA"),
                    UsrDir = reaSource,
                    EbootPath = Path.Combine(sourcePs3Path, "REA", "EBOOT.elf"),
                    GameflowPath = gf,
                    ArchiveCount = Directory.GetFiles(reaSource, "*.str", SearchOption.AllDirectories).Length
                });
            }
        }

        return games;
    }

    private static List<DiscoveredGame> DiscoverXboxGames(string sourceXboxPath, ref int index)
    {
        var games = new List<DiscoveredGame>();
        var xexFiles = Directory.GetFiles(sourceXboxPath, "default.xex", SearchOption.AllDirectories);

        foreach (var xexPath in xexFiles)
        {
            // Skip work / temporary directories
            if (xexPath.Contains("REA_WORK", StringComparison.OrdinalIgnoreCase)) continue;

            string? gameDir = Path.GetDirectoryName(xexPath);
            if (gameDir == null) continue;

            var xex = XexFile.Load(xexPath);
            if (xex == null) continue;

            string relPath = Path.GetRelativePath(sourceXboxPath, xexPath).ToUpperInvariant();
            string region = "Xbox 360";
            if (relPath.Contains("EU")) region = "EU Retail";
            else if (relPath.Contains("US")) region = "US Retail";
            else if (relPath.Contains("GAMEPCPORT")) region = "PC Port Recomp";

            string? gameflowPath = null;
            string gfCandidate = Path.Combine(gameDir, "simpsons_gameflow.lua");
            if (File.Exists(gfCandidate)) gameflowPath = gfCandidate;

            int archiveCount = Directory.GetFiles(gameDir, "*.str", SearchOption.AllDirectories).Length;

            string titleId = xex.ExecutionInfo?.TitleIdHex ?? "45410809";
            string version = xex.ExecutionInfo != null ? $"0.{xex.ExecutionInfo.Version}" : "0.0.0.7";

            games.Add(new DiscoveredGame
            {
                Index = index++,
                Platform = "XBOX360",
                Title = "The Simpsons™ Game",
                TitleId = titleId,
                RegionTag = region,
                Version = version,
                Category = "GAME",
                RootDirectory = gameDir,
                UsrDir = gameDir,
                EbootPath = xexPath,
                GameflowPath = gameflowPath,
                ArchiveCount = archiveCount,
                Xex = xex
            });
        }

        return games;
    }
}
