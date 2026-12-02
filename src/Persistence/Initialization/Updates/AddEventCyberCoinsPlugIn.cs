// <copyright file="AddEventCyberCoinsPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Configures and activates the <see cref="EventCyberCoinsPlugIn"/> with the Cyber Coins of MU Cyber for events, bosses and
/// the monsters of the invasions. A configuration which exists already is replaced.
/// </summary>
[PlugIn]
[Display(Name = PlugInName, Description = PlugInDescription)]
[Guid("EBA176BD-14EA-4350-9EE6-D6BD17D64CD0")]
public class AddEventCyberCoinsPlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug-in name.
    /// </summary>
    internal const string PlugInName = "Cyber Coins for events";

    /// <summary>
    /// The plug-in description.
    /// </summary>
    internal const string PlugInDescription = "Activates the plugin \"Cyber Coins por eventos\" (it needs the cash shop) with a limit of 100 per account and day (midnight in Argentina): Blood Castle 10 (+10 for the weapon), Devil Square 5 alive (+15 for the first), Chaos Castle 25 for the winner, Kanturu 30 to all in the map when the Nightmare dies, Doppelganger 10 alive, boss encounters 15 (+30/+15/+15 for the places 1-3 of the damage), Selupan 20 to all in the map, golden bosses (Titan, Golden Dragon, Lizard King, Tantallos) 5, Red Dragon, White Wizard and Cursed Santa 10. Replaces its configuration.";

    /// <summary>
    /// The monsters which give coins: number, coins and whether all players on the map get them.
    /// </summary>
    public static readonly (short Number, int Coins, bool AllPlayersOnMap)[] Monsters =
    [
        (53, 5, false), // Golden Titan
        (79, 5, false), // Golden Dragon
        (80, 5, false), // Golden Lizard King
        (82, 5, false), // Golden Tantallos
        (44, 10, false), // Red Dragon
        (135, 10, false), // White Wizard
        (476, 10, false), // Cursed Santa
        (459, 20, true), // Selupan
        (361, 30, true), // Nightmare of Kanturu: the game only ends when the Tower of Refinement closes
    ];

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        var configuration = EventCyberCoinsConfiguration.Default;
        foreach (var (number, coins, allPlayersOnMap) in Monsters)
        {
            if (gameConfiguration.Monsters.FirstOrDefault(m => m.Number == number) is { } monster)
            {
                configuration.Monsters.Add(new EventCyberCoinsMonster { Monster = monster, Coins = coins, AllPlayersOnMap = allPlayersOnMap });
            }
        }

        var plugInId = typeof(EventCyberCoinsPlugIn).GUID;
        var plugInConfiguration = gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == plugInId);
        if (plugInConfiguration is null)
        {
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(plugInId);
            plugInConfiguration.TypeId = plugInId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(configuration, new ExistingObjectsReferenceHandler());
        return ValueTask.CompletedTask;
    }
}
