using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using Diligent.Runtime;
using Diligent.Settings;
using Xunit;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Project.Tests;

/// The fixture plugin's settings: one asset, a list of them, and a value that is no asset.
public sealed class LampSettings : ISerializable
{
    [Setting("Bulb", "BulbAsset", "(none)", "Lamp")]
    public Guid BulbId;

    [Setting("Shades", "ShadeAsset", "(none)", "Lamp")]
    public List<Guid> ShadeIds = [];

    [Setting("Brightness", "Lamp")]
    public uint Brightness = 3;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "bulbId", ref BulbId);
        ar.Key("shadeIds");
        SerializeList(ar, ShadeIds);
        SerializeValue(ar, "brightness", ref Brightness);
    }
}

/// The fixture plugin's part, which reads its settings as it loads.
public sealed class LampPart : PluginPart
{
    public LampSettings? Settings;

    public override string PluginId => "lamp";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Settings = context.Settings<LampSettings>();
    }

    public override void Unload(PluginContext context) => Settings = null;
}

/// The assets settings name: those of the plugins a host loaded, each with the plugin's id. A
/// plugin the host did not load names nothing here, as its settings are bytes no type reads.
public sealed class SettingAssetTests
{
    [Fact]
    public void TheAssetsALoadedPluginsSettingsNameEachWithItsPluginsId()
    {
        LampPart lamp = new LampPart();
        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Mcp, "0.1.0", "Linux64");
        Assert.True(host.AddLinked(PluginsListTests.Manifest("lamp", "Linux64"),
            new PluginPart[] { lamp }).IsOk);

        List<string> plugins = [];
        List<string> keys = [];
        List<Guid> ids = [];
        void Walk()
        {
            plugins.Clear();
            keys.Clear();
            ids.Clear();
            SettingFields.ForEachPluginAsset(host, (plugin, key, id) =>
            {
                plugins.Add(plugin);
                keys.Add(key);
                ids.Add(id);
            });
        }

        // Not loaded: nothing.
        Walk();
        Assert.Empty(ids);

        // Loaded, with an asset and a list of two beside a nil entry; the value that is no asset is
        // not named.
        List<EnabledPlugin> entries = [new EnabledPlugin { Id = "lamp" }];
        host.Load(entries, new PluginLoadReport());
        Assert.NotNull(lamp.Settings);
        Guid bulb = Guid.NewGuid();
        Guid shadeA = Guid.NewGuid();
        Guid shadeB = Guid.NewGuid();
        lamp.Settings!.BulbId = bulb;
        lamp.Settings.ShadeIds.Add(shadeA);
        lamp.Settings.ShadeIds.Add(Guid.Empty);
        lamp.Settings.ShadeIds.Add(shadeB);

        Walk();
        Assert.True(ids.Count == 3, $"{ids.Count} named");
        Assert.True((plugins[0] == "lamp") && (keys[0] == "bulbId") && (ids[0] == bulb));
        Assert.True((keys[1] == "shadeIds") && (ids[1] == shadeA));
        Assert.True((keys[2] == "shadeIds") && (ids[2] == shadeB));

        host.Unload();
        Walk();
        Assert.True(ids.Count == 0, "unloaded: nothing");
    }
}
