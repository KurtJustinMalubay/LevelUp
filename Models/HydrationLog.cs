using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace LevelUp.Models;

[Table("hydration_logs")]
public class HydrationLog : BaseModel
{
    [PrimaryKey("id", true)]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("profile_id")]
    public Guid ProfileId { get; set; }

    [Column("amount_ml")]
    public int AmountMl { get; set; }

    [Column("logged_at")]
    public DateTime LoggedAt { get; set; } = DateTime.UtcNow;
}
