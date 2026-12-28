using UnityEngine;

/// <summary>
/// Eight-direction stun pose: sprite-sheet frame 6 of each Roll direction
/// (e.g. Jyn-Roll_6 / _13 / _20 … — not anim keyframe index 5).
/// </summary>
[CreateAssetMenu(menuName = "TOM/Player/Status Pose Set", fileName = "StatusPoseSet")]
public class PlayerStatusPoseSet : ScriptableObject
{
    [Tooltip("Order: Down, DownLeft, Left, UpLeft, Up, UpRight, Right, DownRight.")]
    public Sprite[] directions = new Sprite[8];

    public Sprite GetForFacing(Vector2 facing)
    {
        if (directions == null || directions.Length == 0)
            return null;

        int idx = FacingToIndex(facing);
        if (idx < 0 || idx >= directions.Length)
            return null;
        return directions[idx];
    }

    /// <summary>
    /// Facing stick (same space as HitX/HitY) → pose index.
    /// </summary>
    public static int FacingToIndex(Vector2 facing)
    {
        if (facing.sqrMagnitude < 0.0001f)
            facing = Vector2.down;

        float angle = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
        int oct = Mathf.RoundToInt(angle / 45f);
        if (oct < 0) oct += 8;
        if (oct >= 8) oct -= 8;

        // oct: 0=Right,1=UpRight,2=Up,3=UpLeft,4=Left,5=DownLeft,6=Down,7=DownRight
        // array: 0=Down,1=DownLeft,2=Left,3=UpLeft,4=Up,5=UpRight,6=Right,7=DownRight
        switch (oct)
        {
            case 0: return 6;
            case 1: return 5;
            case 2: return 4;
            case 3: return 3;
            case 4: return 2;
            case 5: return 1;
            case 6: return 0;
            default: return 7;
        }
    }
}
