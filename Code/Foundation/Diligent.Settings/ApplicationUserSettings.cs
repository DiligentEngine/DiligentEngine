namespace Diligent.Settings;

/// The user's own settings an application keeps (a player's &lt;project&gt;.user.settings.xml),
/// which it offers its subsystems on their manager (RegisterService): each reads and writes its own
/// section, and the application writes the file after they have shut down.
public sealed class ApplicationUserSettings
{
    public ApplicationUserSettings(Settings settings) => Settings = settings;

    /// BORROWED: the application's, outliving the service.
    public Settings Settings { get; }
}
