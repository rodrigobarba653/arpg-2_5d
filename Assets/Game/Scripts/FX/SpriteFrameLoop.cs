using UnityEngine;

/// <summary>Loops a list of sprites on a SpriteRenderer, for props that need no Animator.</summary>
[RequireComponent(typeof(SpriteRenderer))]
public class SpriteFrameLoop : MonoBehaviour
{
    public Sprite[] frames;

    [Min(0.1f)]
    public float framesPerSecond = 10f;

    SpriteRenderer body;

    void Awake()
    {
        body = GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        if (frames == null || frames.Length == 0)
            return;
        body.sprite = frames[(int)(Time.time * framesPerSecond) % frames.Length];
    }
}
