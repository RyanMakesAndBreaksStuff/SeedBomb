namespace SeedBomb.Services.Ui;

/// <summary>Icon shown beside a finished run's headline.</summary>
public enum RunOutcomeGlyph
{
    /// <summary>Every row was written.</summary>
    Success,
    /// <summary>The run finished with rejections or was cancelled.</summary>
    Warning,
    /// <summary>The run failed.</summary>
    Error,
}
