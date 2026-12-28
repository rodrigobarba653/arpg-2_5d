using UnityEngine;

/// <summary>
/// Fixed-size memory of positions, newest first. When full, the oldest one is overwritten.
/// EnemyAI keeps two: where it saw the player, and its own footsteps away from patrol.
/// </summary>
public class PositionTrail
{
    readonly Vector3[] points;
    int next;

    public int Count { get; private set; }
    public int Capacity => points.Length;

    public PositionTrail(int capacity)
    {
        points = new Vector3[capacity];
    }

    public void Add(Vector3 point)
    {
        points[next] = point;
        next = (next + 1) % points.Length;
        if (Count < points.Length)
            Count++;
    }

    /// <summary>1 is the newest point, Count the oldest.</summary>
    public Vector3 FromNewest(int age) => points[IndexOf(age)];

    public void MoveNewest(Vector3 point) => points[IndexOf(1)] = point;

    public void RemoveNewest()
    {
        if (Count <= 0)
            return;

        next = IndexOf(1);
        Count--;
    }

    public void Clear()
    {
        Count = 0;
        next = 0;
    }

    int IndexOf(int age) => (next - age + points.Length * 2) % points.Length;
}
