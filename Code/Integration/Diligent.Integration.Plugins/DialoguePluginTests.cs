using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Domain;
using Diligent.Engine.Project;
using Diligent.Engine.Composition;
using Diligent.Engine.Run;
using Diligent.Runtime;
using Diligent.Sequencing;
using Dialogue;
using Xunit;

namespace Diligent.Integration.Plugins;

/// The engine's official dialogue plugin, linked here as the engine's hosts link it: its manifest
/// reads and passes the host's checks, an editor links its four parts, and a project that enables
/// it loads it: the project's settings for it read into its settings type, its domain added to the
/// engine's composition (the factories for a cooked dialogue file and cast), a runner in every run
/// whose flags live in the run's save, and all of it taken out again when it unloads.
///
/// ONE COLLECTION FOR EVERY CASE THAT LOADS A PLUGIN, since the plugin registry, the scene
/// contributions and the composition are all global: a case of another class loading one at the
/// same time would see the other's domain, and the navigation row found the sharper form of it,
/// a contribution list modified while a composition walked it.
[Collection("ProcessPlugins")]
public class DialoguePluginTests
{
    private const string Id = "dialogue";

    /// Dialogue depends on audio, which plays through its backend: both are enabled beside it.
    internal static void EnableAudio(List<EnabledPlugin> entries)
    {
        System.ArgumentNullException.ThrowIfNull(entries);

        foreach (string id in (string[])["audio_miniaudio", "audio"])
        {
            entries.Add(new EnabledPlugin { Id = id });
        }
    }

    [Fact]
    public void TheDialoguePluginIsLinkedWithItsFourPartsAndItsManifestPassesTheChecks()
    {
        PluginParts.Link();

        bool[] seen = new bool[PluginPartKinds.Count];
        foreach (PluginPart part in PluginRegistry.Parts)
        {
            if (part.PluginId != Id)
            {
                continue;
            }

            Assert.False(seen[(int)part.Kind], "one part a kind");
            seen[(int)part.Kind] = true;
            PluginManifest manifest = new PluginManifest();
            Assert.True(PluginManifest.Read(part.ManifestXml, manifest).IsOk);
            for (int i = 0; i < PluginPartKinds.Count; i++)
            {
                Assert.True(manifest.HasPart((PluginPartKind)i));
            }

            StringBuilder why = new StringBuilder();
            Assert.True(manifest.Check(EngineVersion.Version, why), why.ToString());
            Assert.NotNull(manifest.FindPlatform(PluginHost.HostPlatform));
        }

        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            Assert.True(seen[i], "every kind linked, as an editor links them");
        }
    }

    [Fact]
    public void AProjectThatEnablesDialogueLoadsItItsSettingsReadItsDomainAddedAndARunnerInEveryRun()
    {
        PluginParts.Link();

        DialogueSettings chosen = new DialogueSettings();
        chosen.ProvidedFlags.Add("seen_*");
        chosen.StockBox = true;
        EnabledPlugin entry = new EnabledPlugin();
        entry.Id = Id;
        Assert.True(EnabledPlugin.WriteSettings(chosen, entry.Settings).IsOk);
        List<EnabledPlugin> entries = [];
        EnableAudio(entries);
        entries.Add(entry);

        // What another test registered by hand.
        SequenceTracks.Unregister<DialogueLineTrack>();
        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Player, EngineVersion.Version);
        EnginePluginServices engineServices = new EnginePluginServices();
        Assert.True(engineServices.Attach(host));
        Assert.True(host.AddRegistered().IsOk);
        host.Load(entries, new PluginLoadReport());
        Assert.True(host.IsLoaded(Id));
        DialogueSettings? held = host.Settings(Id) as DialogueSettings;
        Assert.True(held != null, "the plugin's settings, read into its type");
        Assert.True(host.SettingsRead(Id));
        Assert.True((held!.ProvidedFlags.Count == 1) && (held.ProvidedFlags[0] == "seen_*"));
        Assert.True(held.StockBox);
        Assert.True(held.FlagPrefix == "flag.", "what the entry left out keeps its default");

        // The domain: its resource types, which the composition builds the factories from.
        Assert.True(HasDomain(Id));
        Assert.True(SourceRegistered());
        Assert.True(SequenceTracks.IsRegistered(typeof(DialogueLineTrack)), "its track kind");

        // Every run gets a runner. Its flags go in the store the game gives it, under the
        // settings' prefix, and nowhere else: before it is given one they last the run only.
        const string SavesFolder = "scratch_dialogue_saves";
        FileSystem.RemoveDirectoryRecursive(SavesFolder);
        try
        {
            using (ApplicationRun run = new ApplicationRun())
            {
                string folder = SavesFolder;
                run.SetSavesFolder(folder);
                RunSaves saves = run.Saves;
                DialogueRunService? runner = run.Get<DialogueRunService>();
                Assert.NotNull(runner);
                Assert.False(runner!.IsPlaying);
                runner.SetFlag("before", true);
                Assert.True(runner.Flag("before"), "kept for the run");
                Assert.False(saves.Global.Values.Has("flag.before"));

                SaveStoreHandle slot = saves.OpenSlot("1");
                Assert.False(runner.UseSave(saves.StoreOf(saves.ReadSlot("1"))),
                    "a slot read is refused");
                RunSaves other = new RunSaves();
                Assert.False(runner.UseSave(other.StoreOf(new SaveStoreHandle(1))),
                    "another run's store is refused");

                Assert.True(runner.UseSave(saves.StoreOf(slot)));
                Assert.False(runner.Flag("before"), "the run's scratch is no playthrough's");
                runner.SetFlag("met_keeper", true);
                Assert.True(saves.Resolve(slot)!.Values.GetBool("flag.met_keeper", false));
                Assert.False(saves.Global.Values.Has("flag.met_keeper"));
                Assert.True(runner.Flag("met_keeper"));

                // A slot closed leaves the runner with no store: scratch again, never the global
                // store.
                saves.CloseSlot();
                Assert.False(runner.Flag("before"), "the scratch went when the store was given");
                runner.SetFlag("after", true);
                Assert.False(saves.Global.Values.Has("flag.after"));
                Assert.True(runner.UseSave(saves.StoreOf(saves.GlobalHandle)),
                    "a game with one save");
                runner.SetFlag("met_keeper", true);
                Assert.True(saves.Global.Values.GetBool("flag.met_keeper", false));
                Assert.True(saves.Global.HasChanges);
                Assert.False(runner.Resume(), "nothing saved to resume");
                Assert.False(runner.Play(default, "gate"), "no such file: refused");
            }
        }
        finally
        {
            // AFTER the run is disposed, which is what writes the global save out: the Beef's
            // own case left the file behind for the same reason.
            FileSystem.RemoveDirectoryRecursive(SavesFolder);
        }

        using (ApplicationRun live = new ApplicationRun())
        {
            Assert.NotNull(live.Get<DialogueRunService>());

            host.Unload();
            Assert.Null(live.Get<DialogueRunService>());
        }

        Assert.False(host.IsLoaded(Id));
        Assert.False(HasDomain(Id), "taken out with the plugin");
        Assert.False(SequenceTracks.IsRegistered(typeof(DialogueLineTrack)), "its track kind too");
        Assert.False(SourceRegistered());
    }

    [Fact]
    public void AHostWithoutTheEnginesServiceStillRegistersTheCookedTypesAndAddsNoDomain()
    {
        PluginParts.Link();

        EnabledPlugin entry = new EnabledPlugin();
        entry.Id = Id;
        List<EnabledPlugin> entries = [];
        EnableAudio(entries);
        entries.Add(entry);

        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Player, EngineVersion.Version);
        Assert.True(host.AddRegistered().IsOk);
        host.Load(entries, new PluginLoadReport());
        Assert.True(host.IsLoaded(Id));
        Assert.False(HasDomain(Id), "no engine service, no domain");
        Assert.True(SourceRegistered(), "the cooked types all the same");
        host.Unload();
        Assert.False(SourceRegistered());
    }

    private static bool HasDomain(string id)
    {
        foreach (DomainModule module in EngineComposition.Modules)
        {
            if (module.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    private static bool SourceRegistered() =>
        GlobalSerializableRegistry.Current.IsRegistered(
            TypeId.Of(typeof(DialogueSource).FullName!));
}
