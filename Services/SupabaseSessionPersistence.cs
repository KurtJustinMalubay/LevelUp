using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;

namespace LevelUp.Services;

public sealed class SupabaseSessionPersistence : IGotrueSessionPersistence<Session>
{
    private Session? _session;

    public event Action<Session?>? Changed;

    public void SetInitialSession(Session? session) => _session = session;

    public void SaveSession(Session session)
    {
        _session = session;
        Changed?.Invoke(session);
    }

    public void DestroySession()
    {
        _session = null;
        Changed?.Invoke(null);
    }

    public Session? LoadSession() => _session;
}
