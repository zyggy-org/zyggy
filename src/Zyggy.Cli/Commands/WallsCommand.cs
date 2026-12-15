using System.CommandLine;

using Zyggy.Core.Registry;
using Zyggy.Core.Verbs;

namespace Zyggy.Cli.Commands;

/// <summary>
/// <c>zyggy walls</c> (spec 67 BR-13): prints the known walls that ship with this version, one per line, each with how it shows and
/// its fix. Reads nothing from the machine or the bus.
/// </summary>
internal static class WallsCommand
{
    public static Command Create(VerbIo io)
    {
        var command = new Command("walls", "List the known walls: what stops a job in a way no retry fixes, how each shows and its fix.");
        command.SetAction(async (_, _) =>
        {
            foreach (KnownWall wall in KnownWalls.All)
            {
                await io.Out.WriteLineAsync($"{wall.Id}: {wall.Shows}. Fix: {wall.Fix}");
            }

            return ExitCodes.Ok;
        });
        return command;
    }
}
