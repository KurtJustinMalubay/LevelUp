using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using LevelUp.Services;

namespace LevelUp.Models;

[Table("user_ai_settings")]
public class UserAiSettings : BaseModel
{
    [PrimaryKey("user_id", false)]
    public Guid UserId { get; set; }

    [Column("provider")]
    public string Provider { get; set; } = AiProviders.OpenAiCompatible;

    [Column("base_url")]
    public string ApiBaseUrl { get; set; } = AiSettingsService.DefaultBaseUrl(AiProviders.OpenAiCompatible);

    [Column("model")]
    public string Model { get; set; } = "";

    [Column("api_key_ciphertext")]
    public string ApiKeyCiphertext { get; set; } = "";

    [Column("auto_detect_model")]
    public bool AutoDetectModel { get; set; } = true;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
