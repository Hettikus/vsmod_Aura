using Aura;
using ExampleMod;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

internal static class ContractTests
{
    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(ContractTests).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    internal static void Run(Action<bool,string> check)
    {
        string baseline = Resource("public-api-v1.txt"), actual = PublicApi.Describe();
        if (baseline != actual)
            throw new Exception("Review public API changes. Removed: " +
                string.Join(", ",baseline.Split('\n').Except(actual.Split('\n'))) + " Added: " +
                string.Join(", ",actual.Split('\n').Except(baseline.Split('\n'))));
        check(true,"Aura public API matches v1");

        // These are serialized 0.5.75 trees, not snapshots written by the reader under test.
        var fixture = JObject.Parse(Resource("save-v1.json"));
        byte[] Bytes(string key) => Convert.FromBase64String((string)fixture[key]!);
        string Sample(string key) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",key+".json"));
        var data = new Dictionary<string,object> {
            ["aura:generation"] = (long)fixture["generation"]!, ["aura:elapsedMs"] = (long)fixture["elapsedMs"]!
        };
        var world = GameProxy.Make<ISaveGame>((method,args) => {
            var key = (string)args![0]!;
            if (method == "GetData") return data.TryGetValue(key,out var value) ? value : args[1];
            if (method != "StoreData") throw new Exception(method);
            data[key] = args[1]!;
            return null;
        });
        using var server = new SimulatedServer();
        var aura = server.System;
        var runtime = server.Runtime;
        long saved = SaveFormat.Load(world,runtime);
        check(saved == 12000 && runtime.Generation == 7 && !runtime.Disabled, "unmarked v1 world keeps time and generation");
        SaveFormat.SaveMode(world,runtime);
        check((int)data["aura:schemaVersion"] == 1 && SaveFormat.Load(world,runtime) == saved,
            "v1 marker and mode survive a world save");
        server.Time = saved + 8000;
        var entity = new TestHost();
        entity.Attributes.FromBytes(Bytes("entity"));
        runtime.Restore(entity,true);
        var status = aura.GetActiveEffects(entity).Single();
        check(status.Code == "example:speed-brew" && status.Source == "example:drink" && status.RemainingMs == 58000 &&
            Math.Abs(entity.Stats.GetBlended("walkspeed")-1.2f)<.00001, "upgrade restores brew, pauses offline time and waits for grant owner");
        var talent = aura.ValidateJson(Sample("talent"),"example");
        check(ProviderUsage.SetTalent(aura,entity,talent,2).Outcome == ApplicationOutcome.Restored &&
            aura.GetTagLimit(entity,"brew") == 4, "provider reconfirms saved tier two grant");
        check(ProviderUsage.SetTalent(aura,entity,talent,0).Outcome == ApplicationOutcome.Removed, "provider withdraws grant");

        var armor = new ItemStack(new Item { Code=new("example:armor"), Durability=1000 });
        armor.Attributes = TreeAttribute.CreateFromBytes(Bytes("item"));
        var oil = aura.Storage(armor);
        check(oil.IsActive("oil") && oil.Get("oil") is {RemainingWear:82.5,Spec.Code:"example:flexibility"} &&
            Math.Abs(ItemModifiers.Value(armor,"durabilityLoss",1,server.Time,runtime.Generation) - 1.3) < 1e-6,
            "upgrade preserves partially worn coating and item multiplier");
        var behavior = new AuraStorageBehavior(null!);
        behavior.FromTreeAttributes(TreeAttribute.CreateFromBytes(Bytes("block")), null!);
        EffectStorage Shrine(AuraStorageBehavior b) =>
            new(runtime,b.Attributes,new("block","example:shrine"),()=>{},_=>{},null);
        var shrine = Shrine(behavior);
        check(shrine.Get("dose") is {Charges:3,ExpiresAtMs:100000} &&
            shrine.Apply("dose",new TestHost(),"example:shrine"), "upgraded block dose retains absolute expiry and applies");
        var tree = new TreeAttribute();
        behavior.ToTreeAttributes(tree);
        var reopened = new AuraStorageBehavior(null!);
        reopened.FromTreeAttributes(TreeAttribute.CreateFromBytes(tree.ToBytes()),null!);
        check(Shrine(reopened).Get("dose") is {Charges:2,ExpiresAtMs:100000}, "spent charge survives second save");
        var portion = new ItemStack(new Item { Code=new("example:potion") });
        ProviderUsage.Craft(aura,portion,Sample("brew"),.15,true);
        var recipient = new TestHost();
        check(ProviderUsage.Drink(aura,portion,recipient) && aura.GetTagLimit(recipient,"brew")==2 &&
            Math.Abs(recipient.Stats.GetBlended("walkspeed")-1.15f)<.00001, "compiled provider craft and drink example");
        server.Time += 58000;
        runtime.Schedule.Dispatch(server.Time);
        check(!aura.HasEffect(entity,status.Code) && aura.HasEffect(recipient,status.Code),"restored deadline expires independently");

        var future = new TestHost();
        future.Attributes.FromBytes(Bytes("entity"));
        var root = future.Attributes.GetTreeAttribute("aura");
        root.SetInt("schemaVersion",2);
        root.SetLong("generation",8);
        var before = future.Attributes.ToBytes();
        runtime.Restore(future,true);
        check(aura.PreviewDirect(future,talent,"example:new").Failure == ApplicationFailure.InvalidStorage &&
            aura.ApplyDirect(future,talent,"example:new").Failure == ApplicationFailure.InvalidStorage &&
            aura.RemoveBySource(future,"example:skill") == 0 && before.SequenceEqual(future.Attributes.ToBytes()),
            "unknown entity schema stays untouched");
        runtime.InitializeWorld(8,true);
        SaveFormat.SaveMode(world,runtime);
        runtime.InitializeWorld(0,false);
        check(SaveFormat.Load(world,runtime) == saved && runtime.Generation == 8 && runtime.Disabled &&
            (int)data[SaveFormat.WorldKey] == 1, "uninstall epoch and disabled mode survive the format marker");
        data[SaveFormat.WorldKey] = 2;
        data["aura:generation"] = 9L;
        try { SaveFormat.Load(world,runtime); throw new Exception("Accepted a newer save format"); }
        catch (InvalidDataException) { check(runtime.Generation == 8 && runtime.Disabled && (int)data[SaveFormat.WorldKey]==2,
            "reject unknown world version before changing state"); }
    }
}
