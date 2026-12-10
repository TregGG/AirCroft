using System;

namespace AirCroft.Abilities
{
    public enum AbilitySlotType : byte
    {
        BasicFire = 0,
        SecondaryFire = 1,
        Tactical = 2,
        Ultimate = 3
    }

    public enum AbilityResourceMode : byte
    {
        Cooldown = 0,
        Charges = 1,
        Heat = 2,
        UltimateCharge = 3
    }

    public enum AbilityInputMode : byte
    {
        Hold = 0,
        Press = 1,
        HoldAndRelease = 2
    }

    public enum AbilityHardpointType : byte
    {
        Muzzle = 0,
        WingPylon = 1,
        Exhaust = 2,
        Center = 3
    }

    public enum AbilityAimMode : byte
    {
        NoseForward = 0,
        CursorAim = 1
    }

    /// <summary>
    /// Mutable runtime parameters computed from an AbilityDefinitionSO plus any active modifier cards.
    /// </summary>
    [Serializable]
    public struct AbilityRuntimeParams
    {
        public float CooldownSeconds;
        public int MaxCharges;
        public float ChargeRegenSeconds;
        public float HeatPerUse;
        public float HeatCoolRate;
        public float OverheatPenaltySeconds;
        public float UltCost;
        public float UltPassivePerSecond;

        public float FireRatePerSecond;
        public float Damage;
        public float ProjectileSpeed;
        public int ProjectileCount;
        public float SpreadDeg;
        public float DurationSeconds;
        public float SpeedMultiplier;
        public float TurnMultiplier;
        public float RollMultiplier;
        public float Range;
        public float HitRadius;
        public float BlastRadius;

        public static AbilityRuntimeParams Default => new AbilityRuntimeParams
        {
            CooldownSeconds = 1f,
            MaxCharges = 2,
            ChargeRegenSeconds = 4f,
            HeatPerUse = 0.08f,
            HeatCoolRate = 0.28f,
            OverheatPenaltySeconds = 2.5f,
            UltCost = 100f,
            UltPassivePerSecond = 4f,
            FireRatePerSecond = 8f,
            Damage = 15f,
            ProjectileSpeed = 320f,
            ProjectileCount = 1,
            SpreadDeg = 1.2f,
            DurationSeconds = 3f,
            SpeedMultiplier = 1.5f,
            TurnMultiplier = 0.85f,
            RollMultiplier = 1.05f,
            Range = 650f,
            HitRadius = 2.2f,
            BlastRadius = 14f
        };
    }

    /// <summary>
    /// Compact replicated state for one ability slot inside NetworkAbilityLoadout.
    /// </summary>
    [Serializable]
    public struct AbilitySlotNetState
    {
        public string AbilityId;
        public uint CooldownEndTick;
        public uint ChargeRegenEndTick;
        public byte Charges;
        public float ResourceValue; // Heat (0..1) or UltCharge (0..UltCost)
        public bool IsOverheated;
        public uint FireSequence;
    }

    /// <summary>
    /// Hook interface implemented by future powerup/modifier cards to alter ability stats or behavior.
    /// </summary>
    public interface IAbilityModifier
    {
        void ModifyParams(AbilitySlotType slot, ref AbilityRuntimeParams parameters);
        void OnServerActivated(AbilityContext context, AbilitySlotType slot);
        void OnClientEffects(AbilityContext context, AbilitySlotType slot, Vector3Wrapper origin, Vector3Wrapper direction);
    }

    /// <summary>
    /// Lightweight value wrapper avoids UnityEngine dependency in pure data contracts when needed.
    /// </summary>
    public readonly struct Vector3Wrapper
    {
        public readonly UnityEngine.Vector3 Value;
        public Vector3Wrapper(UnityEngine.Vector3 value) => Value = value;
        public static implicit operator UnityEngine.Vector3(Vector3Wrapper w) => w.Value;
        public static implicit operator Vector3Wrapper(UnityEngine.Vector3 v) => new Vector3Wrapper(v);
    }
}
