using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace Beyon2Reason.Enums;

/// <summary>What a unit type is. Written in the data files as camelCase text, for example "combatUnit".</summary>
[JsonConverter(typeof(StringEnumConverter), typeof(CamelCaseNamingStrategy))]
public enum UnitKind
{
    /// <summary>The player's leader: builds, fights, and when it dies it respawns (there is no game over).</summary>
    Commander,

    /// <summary>A mobile builder.</summary>
    Constructor,

    /// <summary>A static building that produces units.</summary>
    Factory,

    /// <summary>Any other static structure: economy buildings, nano turrets, defences.</summary>
    Building,

    /// <summary>A mobile fighting unit.</summary>
    CombatUnit,
}
