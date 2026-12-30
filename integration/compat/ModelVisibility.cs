#if WITH_PML
using Atlas.XUnit;
using Aura;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;

namespace AuraIntegration;

public partial class Compatibility
{
    // A postfix can observe whether Aura skipped the real PML slot method. Empty
    // slots avoid accessing the texture atlas when PML is allowed to run.
    private static bool? slotRan;
    private static void ObserveSlot(bool __runOriginal) => slotRan = __runOriginal;

    [AtlasScenario(TimeoutMs=120000)]
    public async Task ModelVisibility()
    {
        var user = await World.JoinPlayer("Wearer");
        var player = user.Player.Entity;
        var model = AccessTools.TypeByName("PlayerModelLib.WearablesTesselatorBehavior");
        Assert.NotNull(model);
        var wearables = (EntityBehavior)Activator.CreateInstance(model, player)!;
        AccessTools.Property(model, "TesselateItems").SetValue(wearables, false);
        var process = AccessTools.DeclaredMethod(model, "ProcessSlot");
        Assert.NotNull(process);
        // PML's 1.23 branch appends ref bool shapeIsCloned. Aura observes only the slot.
        var parameters = process.GetParameters();
        Assert.InRange(parameters.Length, 4, 5);
        if (parameters.Length == 5) Assert.Equal(typeof(bool).MakeByRefType(), parameters[4].ParameterType);

        // Atlas only starts the server side. Invoke the packaged client's actual
        // installer and watched-attribute listener, without starting a renderer.
        var client = typeof(AuraSystem).Assembly.GetType("Aura.PlayerVisibilityClient", true)!;
        using var listener = (IDisposable)AccessTools.Constructor(client, [typeof(Vintagestory.API.Client.ICoreClientAPI)]).Invoke([null]);
        AccessTools.Method(client, "Attach").Invoke(listener, [player]);
        var hooks = new Harmony("aura.tests.modelvisibility");
        try
        {
            AccessTools.Method(client, "PatchModelLib").Invoke(null, [hooks, model]);
            hooks.Patch(process, postfix: new HarmonyMethod(typeof(Compatibility), nameof(ObserveSlot)));
            var torso = new ShapeElement { Name = "body", Children = [] };
            torso.FacesResolved![0] = new ShapeElementFace();
            var original = new Shape { Elements = [torso] };
            var bag = new InventoryGeneric(1, GlobalConstants.backpackInvClassName, "1", null);
            var armor = new ItemSlotCharacter(EnumCharacterDressType.ArmorBody, null!);
            var shirt = new ItemSlotCharacter(EnumCharacterDressType.UpperBodyOver, null!);

            bool Process(ItemSlot slot)
            {
                slotRan = null;
                process.Invoke(wearables, parameters.Length == 5
                    ? [slot, bag, original, Array.Empty<string>(), true]
                    : [slot, bag, original, Array.Empty<string>()]);
                return slotRan ?? throw new InvalidOperationException("PML slot observer did not run");
            }

            void Check(bool hideBody, bool hideArmor, bool hideClothing)
            {
                var shape = original;
                // When visible, supply an already cloned shape to avoid PML's client-side asset loader.
                bool cloned = !hideBody;
                string[]? removed = [];
                wearables.OnTesselation(ref shape, "", ref cloned, ref removed);
                Assert.True(cloned);
                Assert.Equal(!hideBody, shape.Elements![0].HasFaces());
                Assert.True(torso.HasFaces());
                Assert.Equal(!hideArmor, Process(armor));
                Assert.Equal(!hideClothing, Process(shirt));
                Assert.Equal(!hideClothing, Process(bag[0]));
            }

            void Hide(string source, string parts)
            {
                var spec = EffectSpec.Parse($$"""
                    {"code":"compat:{{source}}","duration":{"type":"permanent"},
                     "operations":[{"type":"aura:hidePlayerShape","parts":[{{parts}}]}]}
                    """);
                var result = Aura.ApplyDirect(player, spec, source, details:true);
                Assert.True(result.Success && !result.Suppressed, result.Failure.ToString());
            }

            Check(false, false, false);
            Hide("ghost", "\"player\",\"worn\",\"backpack\"");
            Check(true, false, true);
            Hide("cloak", "\"player\",\"armor\"");
            Check(true, true, true);
            Assert.Equal(1, Aura.RemoveBySource(player, "ghost"));
            Check(true, true, false);
            Assert.Equal(1, Aura.RemoveBySource(player, "cloak"));
            Check(false, false, false);
        }
        finally
        {
            hooks.UnpatchAll(hooks.Id);
        }
    }
}
#endif
