using System;

namespace AirCroft.Aircraft
{
    /// <summary>
    /// Serializable temporary or persistent flight handling modifier (e.g., Afterburner, EMP Slow, Overdrive).
    /// Plugged into NetworkAircraft without coupling ability scripts to AircraftFlightMath.
    /// </summary>
    [Serializable]
    public struct FlightModifier
    {
        public string Id;
        public float SpeedMultiplier;
        public float TurnMultiplier;
        public float RollMultiplier;
        public uint ExpireTick;

        public static FlightModifier Identity => new FlightModifier
        {
            Id = string.Empty,
            SpeedMultiplier = 1f,
            TurnMultiplier = 1f,
            RollMultiplier = 1f,
            ExpireTick = 0
        };

        public static FlightModifier Create(string id, float speedMult = 1f, float turnMult = 1f, float rollMult = 1f, uint expireTick = 0)
        {
            return new FlightModifier
            {
                Id = id ?? string.Empty,
                SpeedMultiplier = speedMult,
                TurnMultiplier = turnMult,
                RollMultiplier = rollMult,
                ExpireTick = expireTick
            };
        }
    }
}
