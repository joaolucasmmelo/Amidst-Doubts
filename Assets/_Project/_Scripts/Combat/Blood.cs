using UnityEngine;

// Blood particles built in code (no prefab): a burst (limb off), a bullet hit spray and a dripping stump.
// Drops fall with gravity in world space; each system removes itself when done
public static class Blood
{
    static readonly Color Dark = new Color(0.25f, 0.01f, 0.01f);
    static readonly Color Bright = new Color(0.45f, 0.03f, 0.02f);

    // A spray of drops from the point along the direction (a cone), all at once (a limb coming off)
    public static void Burst(Material material, Vector3 position, Vector3 direction, int count)
    {
        Spray(material, position, direction, count, new Vector2(1.2f, 3.5f), new Vector2(0.02f, 0.06f), 30f, 0.04f);
    }

    // A bullet hit: a small spray out along the shot (exit side) and a few drops back toward the shooter
    public static void Hit(Material material, Vector3 point, Vector3 shot, int count)
    {
        if (count <= 0 || shot.sqrMagnitude < 0.0001f)
        {
            return;
        }
        Vector3 forward = shot.normalized;
        Spray(material, point, forward, count, new Vector2(0.8f, 2.2f), new Vector2(0.012f, 0.035f), 20f, 0.01f);
        Spray(material, point, -forward, Mathf.Max(1, count / 3), new Vector2(0.4f, 1.2f), new Vector2(0.01f, 0.025f), 35f, 0.01f);
    }

    static void Spray(Material material, Vector3 position, Vector3 direction, int count, Vector2 speed, Vector2 size, float angle, float radius)
    {
        ParticleSystem system = Create(material, "Blood Spray", position, direction, null, 0.2f);
        var main = system.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.gravityModifier = 1f;

        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = angle;
        shape.radius = radius;

        var emission = system.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Max(1, count)) });

        system.Play();
        Object.Destroy(system.gameObject, 2.5f);
    }

    // Slow drops falling from a stump for some seconds; follows the bone it's on
    public static void Drip(Material material, Vector3 position, Transform bone, float duration)
    {
        ParticleSystem system = Create(material, "Blood Drip", position, Vector3.down, bone, duration);
        var main = system.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.035f);
        main.gravityModifier = 1f;

        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.04f;

        var emission = system.emission;
        emission.rateOverTime = new ParticleSystem.MinMaxCurve(30f);

        system.Play();
        Object.Destroy(system.gameObject, duration + 1f);
    }

    static ParticleSystem Create(Material material, string name, Vector3 position, Vector3 direction, Transform parent, float duration)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction.sqrMagnitude > 0f ? direction : Vector3.up));

        ParticleSystem system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.duration = Mathf.Max(0.05f, duration);
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(Dark, Bright);
        main.maxParticles = 300;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        if (material != null)
        {
            renderer.sharedMaterial = material;
        }
        return system;
    }
}
