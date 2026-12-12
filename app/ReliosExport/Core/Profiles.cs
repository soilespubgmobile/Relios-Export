namespace ReliosExport.Core;

/// <summary>Programdaki dışa aktarma profilleri; her birinin kendi ayarları vardır.</summary>
public enum ExportProfileId
{
    TikTok,
    YouTube,

    /// <summary>0.17.0. Sırası sonda: ayar dosyasında ad olarak yazılır, eski kayıtlar değişmez.</summary>
    Instagram,
}

public sealed record ExportProfile(ExportProfileId Id, string DisplayName, string FileSuffix)
{
    public string? OzelId { get; init; }
    public string Kimlik => OzelId ?? Id.ToString();
}

public static class Profiles
{
    /// <summary>TikTok: varsayılanı doğrulanmış hedef (1216×2160, 29,97 fps, CRF 18).</summary>
    public static readonly ExportProfile TikTok = new(ExportProfileId.TikTok, "TikTok", "_TikTok");

    /// <summary>YouTube: varsayılanı kaynakla aynı çözünürlük ve kare hızı, yüksek kalite.</summary>
    public static readonly ExportProfile YouTube = new(ExportProfileId.YouTube, "YouTube", "_YouTube");

    /// <summary>Instagram (0.17.0): Reels ve gönderi; varsayılanı kaynakla aynı çözünürlük ve kare hızı.</summary>
    public static readonly ExportProfile Instagram = new(ExportProfileId.Instagram, "Instagram", "_Instagram");

    /// <summary>Arayüzdeki sırayla: TikTok, Instagram, YouTube.</summary>
    public static IReadOnlyList<ExportProfile> All { get; } = [TikTok, Instagram, YouTube];

    public static ExportProfile Get(ExportProfileId id) => id switch
    {
        ExportProfileId.YouTube => YouTube,
        ExportProfileId.Instagram => Instagram,
        _ => TikTok,
    };
}
