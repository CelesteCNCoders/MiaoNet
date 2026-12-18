using System.Globalization;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class ModShareManager
{
    private readonly List<EverestModuleMetadata> recommendedMods = [];
    private readonly Dictionary<string, string> localizedNames = new(StringComparer.Ordinal);

    public int? TargetPlayerID { get; private set; }
    public PlayerMapLocation TargetMap { get; private set; }
    public IReadOnlyList<EverestModuleMetadata> RecommendedMods => recommendedMods;

    public string RecommendedModDescription => string.Join(
        "\n",
        [
            Dialog.Get("miaonet_mod_share_install_list"),
            .. recommendedMods.Select(mod => localizedNames.TryGetValue(mod.Name, out string? name)
                && !string.IsNullOrWhiteSpace(name)
                    ? PFormat.Format(CultureInfo.CurrentCulture, Dialog.Get("miaonet_mod_share_install_list_entry"), name, mod.Name)
                    : mod.Name)
        ]
    );

    public void Remember(OnlinePlayer player)
    {
        TargetPlayerID = player.ID;
        TargetMap = player.Location.Map;
    }

    public void AddRecommendation(string id, string name, Version version)
    {
        if (Everest.Modules.Any(module => module.Metadata.Name == id))
            return;

        int index = recommendedMods.FindIndex(module => module.Name == id);
        if (index >= 0)
        {
            recommendedMods[index].Version = version;
        }
        else
        {
            recommendedMods.Add(new EverestModuleMetadata
            {
                Name = id,
                Version = version
            });
        }
        if (!string.IsNullOrWhiteSpace(name))
            localizedNames[id] = name;
    }

    public void OpenDependencyDownloader()
    {
        Type? downloaderType = typeof(Everest).Assembly.GetType("Celeste.Mod.UI.OuiDependencyDownloader");
        System.Reflection.FieldInfo? missingDependencies = downloaderType?.GetField("MissingDependencies");
        System.Reflection.MethodInfo? gotoDownloader = downloaderType is null
            ? null
            : typeof(Overworld).GetMethod("Goto")?.MakeGenericMethod(downloaderType);
        if (missingDependencies is null || gotoDownloader is null)
            throw new MissingMemberException(SR.DependencyDownloaderUnavailable);

        MiaoNetModule.Instance.MiaoNetContext.Disconnect();
        missingDependencies.SetValue(null, recommendedMods.ToList());
        gotoDownloader.Invoke(Engine.Scene, Array.Empty<object>());
    }
}
