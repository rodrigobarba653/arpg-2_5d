using UnityEngine;

/// <summary>
/// Makes an enemy shot harmless and shrinks it away. Used while an event with
/// Stops Enemies runs, so no shot already in flight hits a player who cannot dodge.
/// </summary>
public class EnemyShotDissolve : MonoBehaviour
{
    const float Duration = 0.2f;

    Vector3 startScale;
    float elapsed;

    /// <summary>
    /// Dissolves the shot if enemies are stopped by an event.
    /// Returns true when the shot must not move or hit anything any more.
    /// </summary>
    public static bool TryDissolve(MonoBehaviour shot)
    {
        if (!shot.enabled)
            return true;
        if (!GameplayLock.IsLocked(GameplayLockChannels.Enemies))
            return false;

        shot.enabled = false;

        foreach (Collider col in shot.GetComponentsInChildren<Collider>())
            col.enabled = false;

        if (shot.TryGetComponent(out Rigidbody body) && !body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        shot.gameObject.AddComponent<EnemyShotDissolve>();
        return true;
    }

    void Awake()
    {
        startScale = transform.localScale;
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        transform.localScale = startScale * Mathf.Clamp01(1f - elapsed / Duration);

        if (elapsed >= Duration)
            Destroy(gameObject);
    }
}
