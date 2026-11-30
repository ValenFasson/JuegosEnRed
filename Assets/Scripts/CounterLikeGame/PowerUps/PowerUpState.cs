using System;

public enum PowerUpType
{
    Speed,
    Healing,
    Damage
}

public sealed class PowerUpState
{
    private float speedMultiplier = 1f;
    private float damageMultiplier = 1f;
    private double speedUntil;
    private double damageUntil;
    private double overhealUntil;
    private float overhealLimit;

    public float MaxHealth { get; }
    public float Health { get; private set; }
    public int Revision { get; private set; }
    public bool IsAlive => Health > 0f;
    public double SpeedUntil => speedUntil;
    public double DamageUntil => damageUntil;
    public double OverhealUntil => overhealUntil;

    public PowerUpState(float maxHealth)
    {
        if (!IsFinite(maxHealth) || maxHealth <= 0f)
            throw new ArgumentOutOfRangeException(nameof(maxHealth));

        MaxHealth = maxHealth;
        Health = maxHealth;
        overhealLimit = maxHealth;
    }

    public PowerUpState Copy()
    {
        return (PowerUpState)MemberwiseClone();
    }

    public float GetSpeedMultiplier(double now)
    {
        return IsAlive && now < speedUntil ? speedMultiplier : 1f;
    }

    public float GetDamageMultiplier(double now)
    {
        return IsAlive && now < damageUntil ? damageMultiplier : 1f;
    }

    public bool TryApply(PowerUpType type, float amount, float duration, double now)
    {
        if (!IsAlive || !IsFinite(amount) || amount <= 0f || !IsFinite(now))
            return false;

        TryExpireOverheal(now);
        if (type == PowerUpType.Healing)
        {
            if (Health >= MaxHealth)
            {
                if (!IsFinite(duration) || duration <= 0f || !IsFinite(now + duration) ||
                    !IsFinite(MaxHealth + amount))
                    return false;

                // Renovar el bono sin acumular vida extra con cada pickup.
                overhealLimit = Math.Max(overhealLimit, MaxHealth + amount);
                Health = Math.Max(Health, MaxHealth + amount);
                overhealUntil = Math.Max(overhealUntil, now + duration);
            }
            else
                Health = Math.Min(MaxHealth, Health + amount);
        }
        else
        {
            if ((type != PowerUpType.Speed && type != PowerUpType.Damage) ||
                amount <= 1f || !IsFinite(duration) || duration <= 0f ||
                !IsFinite(now + duration))
            {
                return false;
            }

            // No acumular multiplicadores ni reducir un efecto más fuerte que siga activo.
            if (type == PowerUpType.Speed)
            {
                speedMultiplier = Math.Max(GetSpeedMultiplier(now), amount);
                speedUntil = Math.Max(speedUntil, now + duration);
            }
            else
            {
                damageMultiplier = Math.Max(GetDamageMultiplier(now), amount);
                damageUntil = Math.Max(damageUntil, now + duration);
            }
        }

        Revision++;
        return true;
    }

    public bool TryDamage(float amount, double now = 0d)
    {
        if (!IsAlive || !IsFinite(amount) || amount <= 0f || !IsFinite(now))
            return false;

        TryExpireOverheal(now);
        Health = Math.Max(0f, Health - amount);
        if (Health <= MaxHealth)
        {
            overhealUntil = 0d;
            overhealLimit = MaxHealth;
        }
        if (!IsAlive)
            ClearEffects();

        Revision++;
        return true;
    }

    public bool TryExpireOverheal(double now)
    {
        if (!IsFinite(now) || overhealUntil == 0d || now < overhealUntil)
            return false;

        Health = Math.Min(Health, MaxHealth);
        overhealUntil = 0d;
        overhealLimit = MaxHealth;
        Revision++;
        return true;
    }

    public void ResetForRound()
    {
        Health = MaxHealth;
        ClearEffects();
        Revision++;
    }

    public object[] ToNetworkData()
    {
        return new object[]
        {
            Revision, Health, speedMultiplier, speedUntil, damageMultiplier, damageUntil,
            overhealUntil, overhealLimit
        };
    }

    public static bool TryFromNetworkData(object data, float maxHealth, out PowerUpState state)
    {
        state = null;
        if (!(data is object[] values) || (values.Length != 6 && values.Length != 8) ||
            !(values[0] is int revision) || revision < 0 ||
            !(values[1] is float health) || !IsFinite(health) || health < 0f ||
            !(values[2] is float speed) || !IsFinite(speed) || speed < 1f ||
            !(values[3] is double speedEnd) || !IsFinite(speedEnd) ||
            !(values[4] is float damage) || !IsFinite(damage) || damage < 1f ||
            !(values[5] is double damageEnd) || !IsFinite(damageEnd) ||
            !IsFinite(maxHealth) || maxHealth <= 0f)
        {
            return false;
        }

        double overhealEnd = 0d;
        float limit = maxHealth;
        if (values.Length == 8)
        {
            if (!(values[6] is double end) || !IsFinite(end) ||
                !(values[7] is float cap) || !IsFinite(cap) || cap < maxHealth)
                return false;
            overhealEnd = end;
            limit = cap;
        }
        if (health > limit || (health > maxHealth && overhealEnd == 0d))
            return false;

        state = new PowerUpState(maxHealth)
        {
            Health = health,
            Revision = revision,
            speedMultiplier = speed,
            speedUntil = speedEnd,
            damageMultiplier = damage,
            damageUntil = damageEnd,
            overhealUntil = overhealEnd,
            overhealLimit = limit
        };
        return true;
    }

    private void ClearEffects()
    {
        speedMultiplier = damageMultiplier = 1f;
        speedUntil = damageUntil = 0d;
        overhealUntil = 0d;
        overhealLimit = MaxHealth;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
