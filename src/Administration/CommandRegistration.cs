using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace Aura;

public sealed partial class AuraSystem
{
    private void Commands()
    {
        server.Permissions.RegisterPrivilege(AdminPrivilege, "Manage Aura effects and diagnostics");
        var commands = server.ChatCommands;
        var root = commands.Create("aura").WithDescription("Inspect and manage Aura effects")
            .RequiresPrivilege(Privilege.chat);
        root.BeginSubCommand("uninstall").WithDescription("Invalidate all Aura effects and block new applications")
            .RequiresPrivilege(Privilege.controlserver)
            .WithArgs(commands.Parsers.OptionalWord("confirmation")).HandleWith(args =>
            {
                if (!initialized) return TextCommandResult.Error("Wait until the world is loaded.");
                if ((string?)args[0] != "confirm")
                    return TextCommandResult.Success("Aura is " + (runtime.Disabled ? "disabled" : "enabled") +
                        ". Back up the world. /aura uninstall confirm permanently clears all Aura effects, including offline ones.");
                areas?.Enable(false);
                int count = runtime.Uninstall(server.World.LoadedEntities.Values.Concat(online));
                foreach (var gear in equipment.Values) gear.Invalidate();
                foreach (var player in online) QueueHud(player);
                SaveMode();
                string message = $"Aura disabled. Cleared {count} loaded hosts and invalidated unloaded records. Save and stop the server before removing Aura.";
                server.Logger.Notification("[Aura] " + message);
                return TextCommandResult.Success(message);
            }).EndSubCommand();
        root.BeginSubCommand("resume").WithDescription("Allow new effects after uninstall cleanup")
            .RequiresPrivilege(Privilege.controlserver).HandleWith(_ =>
            {
                if (!initialized || !runtime.Resume()) return TextCommandResult.Error("Aura is not ready.");
                areas?.Enable(areaPolling);
                SaveMode();
                return TextCommandResult.Success("Aura enabled. Cleared effects stay removed. Providers may issue new grants.");
            }).EndSubCommand();
        foreach (var (name, usage) in CommandUsage)
        {
            root.BeginSubCommand(name).WithDescription("/aura " + name + " " + usage)
                .WithArgs(commands.Parsers.OptionalAll("arguments"))
                .HandleWith(args => RunCommand(args.Caller, name, (string?)args[0] ?? ""))
                .EndSubCommand();
        }
    }
}
