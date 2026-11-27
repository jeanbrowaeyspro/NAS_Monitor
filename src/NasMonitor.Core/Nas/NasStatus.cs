namespace NasMonitor.Nas;

public enum NasState
{
    /// <summary>Pas encore établi (premières vérifications).</summary>
    Unknown,
    Online,
    Offline,
}

/// <summary>
/// État du NAS confirmé par plusieurs pings identiques de suite (3 pour en ligne, 2 pour hors ligne) : un ping perdu
/// ou un NAS qui redémarre ne fait pas clignoter l'icône.
/// </summary>
public sealed class NasStatus
{
    public const int OnlineConfirmations = 3;
    public const int OfflineConfirmations = 2;

    private bool? _pending;
    private int _count;

    public NasState State { get; private set; } = NasState.Unknown;

    /// <summary>Prend en compte un ping. Vrai si l'état confirmé change d'un état connu à l'autre (notification).</summary>
    public bool Report(bool online)
    {
        if (_pending == online)
            _count++;
        else
        {
            _pending = online;
            _count = 1;
        }
        var target = online ? NasState.Online : NasState.Offline;
        if (_count < (online ? OnlineConfirmations : OfflineConfirmations) || State == target)
            return false;
        var previous = State;
        State = target;
        return previous != NasState.Unknown;
    }

    /// <summary>Repart de zéro (adresse du NAS modifiée).</summary>
    public void Reset()
    {
        State = NasState.Unknown;
        _pending = null;
        _count = 0;
    }
}
