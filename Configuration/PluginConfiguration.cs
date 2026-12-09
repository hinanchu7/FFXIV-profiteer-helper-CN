using Dalamud.Configuration;
using Dalamud.Plugin;
using ProfiteerHelper.Localization;

namespace ProfiteerHelper.Configuration;

[Serializable]
public sealed class PluginConfiguration : IPluginConfiguration
{
    private const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;
    public UiLanguage Language { get; set; } = UiLanguage.Chinese;
    public int MinimumUnitPrice { get; set; } = 1;
    public bool AutoFillNewListings { get; set; } = true;
    public bool AutoFillNewListingQuantity { get; set; }

    internal bool Upgrade()
    {
        if (Version >= CurrentVersion)
            return false;

        AutoFillNewListings = true;
        Version = CurrentVersion;
        return true;
    }

    public void Normalize()
    {
        MinimumUnitPrice = Math.Clamp(MinimumUnitPrice, 1, 999_999_999);
    }

    public void Save(IDalamudPluginInterface pluginInterface)
    {
        Normalize();
        pluginInterface.SavePluginConfig(this);
    }
}
