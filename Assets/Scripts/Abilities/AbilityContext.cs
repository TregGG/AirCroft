using AirCroft.Aircraft;
using AirCroft.Combat;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Shared aircraft references passed to every ability runtime during initialization.
    /// </summary>
    public sealed class AbilityContext
    {
        public NetworkAircraft Aircraft { get; }
        public AircraftHardpoints Hardpoints { get; }
        public NetworkAbilityLoadout Loadout { get; }
        public NetworkTargetLock TargetLock { get; }
        public AbilitySlotType Slot { get; }
        public uint LastClientAimTick { get; internal set; }

        public AbilityContext(
            NetworkAircraft aircraft,
            AircraftHardpoints hardpoints,
            NetworkAbilityLoadout loadout,
            NetworkTargetLock targetLock,
            AbilitySlotType slot)
        {
            Aircraft = aircraft;
            Hardpoints = hardpoints;
            Loadout = loadout;
            TargetLock = targetLock;
            Slot = slot;
        }
    }
}
