namespace BridgeLab.Classroom;

public sealed class PublishedPacks
{
    private readonly Dictionary<(string Id, int Version), (MissionPack Pack, byte[] Json)> _packs = new();

    public PublishedPacks(IConfiguration configuration)
    {
        string root = configuration["PublishedContentRoot"] ?? Path.Combine(AppContext.BaseDirectory, "GameContent");
        bool AssetExists(string path) => File.Exists(Path.Combine(root, path[6..]));
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "Content"), "*.json", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == "catalog.json")
                continue;

            byte[] json = File.ReadAllBytes(file);
            var pack = MissionPackLoader.Load(System.Text.Encoding.UTF8.GetString(json), file, AssetExists);
            if (Path.GetFileNameWithoutExtension(file) != pack.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                Path.GetFileName(Path.GetDirectoryName(file)) != pack.Id)
                throw new InvalidDataException($"Published pack identity does not match its path: {file}");

            _packs.Add((pack.Id, pack.Version), (pack, json));
        }
    }

    public IEnumerable<Assignment> Choices => _packs.Values
        .OrderByDescending(item => item.Pack.Version)
        .SelectMany(item => item.Pack.Missions.Select(mission =>
            new Assignment(Guid.Empty, mission.Title, mission.Id, item.Pack.Id, item.Pack.Version)));

    public MissionPack Get(string id, int version) => _packs[(id, version)].Pack;
    public byte[] Bytes(string id, int version) => _packs[(id, version)].Json;

    public Assignment? Find(string id, int version, string missionId) =>
        _packs.TryGetValue((id, version), out var item) &&
        item.Pack.Missions.FirstOrDefault(mission => mission.Id == missionId) is { } mission
            ? new Assignment(Guid.Empty, mission.Title, missionId, id, version) : null;
}
