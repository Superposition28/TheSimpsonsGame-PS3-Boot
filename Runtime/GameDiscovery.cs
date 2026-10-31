using TheSimpsonsGame.Boot.IO;

namespace TheSimpsonsGame.Boot.Runtime;

public class DiscoveredGame
{
    public int Index { get; set; }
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

    public override string ToString()
    {
        string archives = ArchiveCount > 0 ? $"{ArchiveCount} .str archives" : "loose assets";
        string flow = GameflowPath != null ? "Gameflow: Yes" : "Gameflow: No";
        return $"[{Index}] {Title} [{TitleId}] ({RegionTag}) v{Version}\n" +
               $"    Root:   {RootDirectory}\n" +
               $"    USRDIR: {UsrDir} ({archives}, {flow})";
    }
}

public class GameDiscoveryService
{
    public static string FindSourcePs3Root(string startDir)
    {
        string? current = Path.GetFullPath(startDir);
        while (current != null)
        {
            string candidate = Path.Combine(current, "Source", "PS3");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            current = Directory.GetParent(current)?.FullName;
        }

        // Fallback relative path check
        if (Directory.Exists(@"Source\PS3")) return Path.GetFullPath(@"Source\PS3");
        if (Directory.Exists(@"..\..\Source\PS3")) return Path.GetFullPath(@"..\..\Source\PS3");

        return startDir;
    }

    public static List<DiscoveredGame> DiscoverGames(string sourcePs3Path)
    {
        var games = new List<DiscoveredGame>();
        if (!Directory.Exists(sourcePs3Path)) return games;

        // 1. Scan for all PARAM.SFO files
        var sfoFiles = Directory.GetFiles(sourcePs3Path, "PARAM.SFO", SearchOption.AllDirectories);
        int index = 1;

        foreach (var sfoPath in sfoFiles)
        {
            var sfo = ParamSfo.Load(sfoPath);
            if (sfo == null) continue;

            string? gameRoot = Path.GetDirectoryName(sfoPath);
            if (gameRoot == null) continue;

            // Determine region tag from directory path
            string region = "PS3";
            string relPath = Path.GetRelativePath(sourcePs3Path, sfoPath).ToUpperInvariant();
            if (relPath.Contains("DEMO")) region = "DEMO";
            else if (relPath.Contains("EU")) region = "EU Retail";
            else if (relPath.Contains("US")) region = "US Retail";
            else if (relPath.Contains("REA")) region = "REA";

            // Find all candidate USRDIR directories in this game tree
            var candidateUsrDirs = new List<string>();
            string extractedUsrDir = Path.Combine(gameRoot, "-USRDIR---");
            string standardUsrDir = Path.Combine(gameRoot, "USRDIR");

            if (Directory.Exists(extractedUsrDir)) candidateUsrDirs.Add(extractedUsrDir);
            if (Directory.Exists(standardUsrDir)) candidateUsrDirs.Add(standardUsrDir);

            // Also check subdirectories if none found directly
            if (candidateUsrDirs.Count == 0)
            {
                var dirs = Directory.GetDirectories(gameRoot, "*USRDIR*", SearchOption.AllDirectories);
                candidateUsrDirs.AddRange(dirs);
            }

            // Pick the best USRDIR (prioritize one with simpsons_gameflow.lua or more .str archives)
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

            // Check EBOOT
            string? ebootPath = null;
            string[] ebootNames = new[] { "EBOOT.BIN", "EBOOT.elf", "DEMO_EBOOT.elf" };
            foreach (var eb in ebootNames)
            {
                string candidate = Path.Combine(chosenUsrDir, eb);
                if (File.Exists(candidate)) { ebootPath = candidate; break; }
                candidate = Path.Combine(gameRoot, eb);
                if (File.Exists(candidate)) { ebootPath = candidate; break; }
            }

            // Check gameflow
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

        // 2. Also check REA source directory if not already covered
        string reaSource = Path.Combine(sourcePs3Path, "REA", "source");
        if (Directory.Exists(reaSource) && !games.Any(g => g.UsrDir.Equals(reaSource, StringComparison.OrdinalIgnoreCase)))
        {
            string gf = Path.Combine(reaSource, "simpsons_gameflow.lua");
            if (File.Exists(gf))
            {
                games.Add(new DiscoveredGame
                {
                    Index = index++,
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
}

