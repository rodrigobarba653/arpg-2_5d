using UnityEngine;

/// <summary>
/// Drawing of a beam that already hit: it is erased from the muzzle to the impact, so the
/// line never stays tied to a place the shooter has left. It does no damage.
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class EnemyBeamTrail : MonoBehaviour
{
    LineRenderer line;
    Material material;
    Vector3 origin;
    Vector3 end;
    float duration;
    float elapsed;

    public static void Spawn(Vector3 origin, Vector3 end, float width, Color color, float duration)
    {
        var trail = new GameObject("EnemyBeam").AddComponent<EnemyBeamTrail>();
        trail.origin = origin;
        trail.end = end;
        trail.duration = Mathf.Max(0.05f, duration);
        trail.Build(width, color);
        VfxSeeThrough.Apply(trail.gameObject);
    }

    void Build(float width, Color color)
    {
        line = GetComponent<LineRenderer>();
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.startWidth = width;
        line.endWidth = width;
        line.numCapVertices = 2;
        line.startColor = color;
        line.endColor = color;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            material = new Material(shader);
            line.material = material;
        }

        line.SetPosition(0, origin);
        line.SetPosition(1, end);
    }

    void Update()
    {
        elapsed += EnemyClock.deltaTime;
        if (elapsed >= duration)
        {
            Destroy(gameObject);
            return;
        }

        // Slow at first, so the whole line is seen for an instant.
        float t = elapsed / duration;
        line.SetPosition(0, Vector3.Lerp(origin, end, t * t));
    }

    void OnDestroy()
    {
        if (material != null)
            Destroy(material);
    }
}
