// <copyright file="LimitConnectionsPerIpPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Activates the <see cref="MaximumConnectionsPerIpPlugIn"/> with three accounts per IP address at the same time.
/// Characters in offline leveling count, too.
/// </summary>
[PlugIn]
[Display(Name = PlugInName, Description = PlugInDescription)]
[Guid("7FE0A4DC-EE3D-43D2-A0C7-3D05E6204BB2")]
public class LimitConnectionsPerIpPlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug-in name.
    /// </summary>
    internal const string PlugInName = "Three accounts per IP address";

    /// <summary>
    /// The plug-in description.
    /// </summary>
    internal const string PlugInDescription = "Activates the limit of connections per IP address with three accounts at the same time; characters in offline leveling count, too.";

    /// <summary>
    /// The maximum of accounts per IP address.
    /// </summary>
    internal const int MaximumConnectionsPerIp = 3;

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 2, 13, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        var plugInId = typeof(MaximumConnectionsPerIpPlugIn).GUID;
        var plugInConfiguration = gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == plugInId);
        if (plugInConfiguration is null)
        {
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(plugInId);
            plugInConfiguration.TypeId = plugInId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(new MaximumConnectionsPerIpPlugInConfiguration { MaximumConnectionsPerIp = MaximumConnectionsPerIp }, new ExistingObjectsReferenceHandler());
        return ValueTask.CompletedTask;
    }
}
