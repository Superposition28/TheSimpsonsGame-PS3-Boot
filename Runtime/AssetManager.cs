using TheSimpsonsGame.Boot.Formats;
using TheSimpsonsGame.Boot.IO;

namespace TheSimpsonsGame.Boot.Runtime;

public class AssetManager
{
    private readonly Dictionary<uint, StrAssetRecord> _assetsByHash = new();
    private readonly Dictionary<string, StrAssetRecord> _assetsByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<StrAssetRecord>> _assetsByType = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<StrSimGroupRecord> _simGroups = new();

    private readonly Dictionary<string, PreinstancedMesh> _meshCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextureDictionary> _txdCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LocalizationTable> _locCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MsbFile> _msbCache = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<uint, string> KnownEntityClassHashes { get; } = new();

    public int TotalMountedArchives { get; private set; }
    public int TotalMountedAssets => _assetsByHash.Count;
    public int TotalMountedSimGroups => _simGroups.Count;

    public AssetManager()
    {
        InitializeKnownEntityClasses();
    }

    private void InitializeKnownEntityClasses()
    {
        // 149 entity types registered in EBOOT.elf (0x00054A9C -> 0x003EC9B0 / 0x0047C168)
        string[] classes =
        [
            "NPCDash", "NPCDashEatingContestant", "NPCEatingContestant", "NPCMobMember",
            "NPCMelee", "NPCRanged", "NPCMeleeFollower", "NPCMeleeRanged",
            "NPCMeleeRangedFollower", "NPCRangedGuard", "NPCMeleeGuard", "NPCLardLad",
            "NPCNinja", "NPCBerserker", "NPCSelmattyShire", "NPCSelmattyLair",
            "NPCShakespeare", "NPCMobileRangedFloater", "Attacher", "BartPlayer",
            "BoundingVolumeCameraModifierInfo", "BusStop", "CameraTrigger", "Checkpoint",
            "CollectObjectsTuningRelay", "Collectible", "CombatKnowledgeTuningRelay", "CrowdAudio",
            "Counter", "DamageableProp", "DestructibleDynamicObject", "DissolvePlatform",
            "Door", "DynamicObjectAudio", "DynamicObjectTrigger", "EnterExitTrigger",
            "EntityDamageDealer", "EntityDensityManager", "EntityFilter", "EntityList",
            "EntityMeter", "EpisodeComplete", "EpisodeLauncher", "EventText",
            "ExplodingItem", "FadeScreenFx", "FleeArea", "FollowTargetRelay",
            "Food", "GummiFood", "FreelookCameraInfo", "Fulcrum",
            "FuncConveyorBelt", "FuncMover", "FuncPusher", "FuncRotate",
            "FuncSpawn", "ChatterGlobalCullingDistance", "GraphMoverController", "GrappleSurface",
            "GummiObject", "HandOfGodChaseCameraInfo", "HandOfGodCursor", "HandOfGodPort",
            "HandOfGodTrigger", "HeliumPort", "HoGCollectible", "HoGDestructibleObject",
            "HoGPuzzleObject", "HomerPlayer", "ItemPlantPoint", "LadderSurface",
            "LedgeHangSurface", "LerpCameraInfo", "LisaPlayer", "Maggie",
            "MaggieCameraInfo", "MaggieDeployPoint", "MargePlayer", "MessageBox",
            "MobInteractDamageableProp", "MobInteractDestructible", "MobInteractNode", "MobInteractTuningRelay",
            "MobItemRandomizer", "MobMembershipModifier", "ModalScreenEvent", "NPCBase",
            "NPCGuardTuningRelay", "NodeController", "ObjectDropRandomizer", "PathfinderMusicControl",
            "PingPongPlatform", "Player", "PlayerModeNotify", "PlayerMusicMessageHandler",
            "PlayerStart", "PlayerTuningOverride", "PointCameraInfo", "PoleSurface",
            "PopulationControlSpawner", "Projectile", "PushPopCameraPostBlendModifier", "RotatingDoor",
            "RPGSystem", "RPGSpecialAttack", "ScoreObjective", "ScriptableProp",
            "ScriptedSequence", "SendScoreEvent", "SetFollowTarget", "DeathSequencer",
            "ShakeCameraModifierInfo", "SimpleChaseCameraInfo", "SimpleObjective", "SimpleTeleport",
            "SlidingDoor", "SpaceInvader", "SpinPlatform", "SplineCameraInfo",
            "StreamInterior", "StreamSet", "StreamWatcher", "Switch",
            "TestEntityDistance", "TestEntityExists", "TestLastDamage", "TestPlayerInput",
            "TestScore", "TestVariableContainer", "TextMenu", "ThoughtBubble",
            "TouchDetector", "TouchDetectorHurt", "TrackingCameraInfo", "Trampoline",
            "TriggerBox", "TriggerHurt", "TuningOverrideCollectible", "Turret",
            "Updraft", "WireGrabSurface", "LetterBoxFx", "PassiveHeadTrackTarget",
            "SentientMutator", "Timer", "TuningOverrideEvent", "VariableCollectible",
            "RenderTunables",
        ];

        foreach (var c in classes)
        {
            uint hash = StringHash.Hash(c);
            KnownEntityClassHashes[hash] = c;
        }
    }

    public void MountArchive(string archivePath)
    {
        if (!File.Exists(archivePath)) return;

        var archive = StrArchive.Load(archivePath);
        TotalMountedArchives++;

        foreach (var asset in archive.Assets)
        {
            uint hash = StringHash.Hash(asset.ObjectName);
            _assetsByHash[hash] = asset;

            if (!string.IsNullOrWhiteSpace(asset.AssetPath))
            {
                _assetsByPath[asset.AssetPath] = asset;
            }

            if (!_assetsByType.TryGetValue(asset.ResourceType, out var list))
            {
                list = new List<StrAssetRecord>();
                _assetsByType[asset.ResourceType] = list;
            }
            list.Add(asset);
        }

        _simGroups.AddRange(archive.SimGroups);
    }

    public StrAssetRecord? FindAsset(string nameOrPath)
    {
        if (_assetsByPath.TryGetValue(nameOrPath, out var a))
            return a;

        uint hash = StringHash.Hash(nameOrPath);
        if (_assetsByHash.TryGetValue(hash, out a))
            return a;

        return null;
    }

    public IReadOnlyList<StrAssetRecord> GetAssetsByType(string resourceType)
    {
        if (_assetsByType.TryGetValue(resourceType, out var list))
            return list;
        return Array.Empty<StrAssetRecord>();
    }

    public PreinstancedMesh? LoadPreinstancedMesh(string nameOrPath)
    {
        if (_meshCache.TryGetValue(nameOrPath, out var cached))
            return cached;

        var record = FindAsset(nameOrPath);
        if (record == null) return null;

        var mesh = PreinstancedMesh.Parse(record.Payload, record.ObjectName);
        if (mesh != null)
        {
            _meshCache[nameOrPath] = mesh;
        }
        return mesh;
    }

    public TextureDictionary? LoadTextureDictionary(string nameOrPath)
    {
        if (_txdCache.TryGetValue(nameOrPath, out var cached))
            return cached;

        var record = FindAsset(nameOrPath);
        if (record == null) return null;

        var txd = TextureDictionary.Parse(record.Payload);
        if (txd != null)
        {
            _txdCache[nameOrPath] = txd;
        }
        return txd;
    }

    public LocalizationTable? LoadLocalizationTable(string nameOrPath)
    {
        if (_locCache.TryGetValue(nameOrPath, out var cached))
            return cached;

        var record = FindAsset(nameOrPath);
        if (record == null) return null;

        var loc = LocalizationTable.Parse(record.Payload);
        if (loc != null)
        {
            _locCache[nameOrPath] = loc;
        }
        return loc;
    }

    public MsbFile? LoadMsbFile(string nameOrPath)
    {
        if (_msbCache.TryGetValue(nameOrPath, out var cached))
            return cached;

        var record = FindAsset(nameOrPath);
        if (record == null) return null;

        var msb = MsbFile.Parse(record.Payload);
        if (msb != null)
        {
            _msbCache[nameOrPath] = msb;
        }
        return msb;
    }

    public List<SimGroup> LoadAllSimGroups()
    {
        var result = new List<SimGroup>();
        foreach (var r in _simGroups)
        {
            var g = SimGroup.Parse(r.Body, KnownEntityClassHashes);
            if (g != null)
            {
                result.Add(g);
            }
        }
        return result;
    }
}

