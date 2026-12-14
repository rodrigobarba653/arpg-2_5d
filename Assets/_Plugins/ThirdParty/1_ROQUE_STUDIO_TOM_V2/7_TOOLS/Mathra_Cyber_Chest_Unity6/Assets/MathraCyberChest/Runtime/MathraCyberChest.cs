using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Mathra.Chests
{
    [DisallowMultipleComponent]
    public sealed class MathraCyberChest : MonoBehaviour
    {
        [Header("Lid")]
        public Transform hinge;
        public Vector3 localOpenAxis = Vector3.right;
        public float openAngle = -105f;
        [Min(.01f)] public float openSeconds = .65f;
        [Min(.01f)] public float closeSeconds = .45f;
        public AnimationCurve openEase = new AnimationCurve(new Keyframe(0,0,0,0),new Keyframe(.22f,.08f,1f,1f),new Keyframe(.75f,.92f,1f,1f),new Keyframe(1,1,0,0));
        public AnimationCurve closeEase = AnimationCurve.EaseInOut(0,0,1,1);
        [Header("Interaction")]
        public bool startsOpen;
        public bool allowCloseAfterLoot = true;
        public bool locked;
        public Transform player;
        [Min(0)] public float interactionDistance = 2.5f;
        public bool requirePlayerInRange = true;
        public bool debugKeyboardE;
        [Header("Collectible sheen")]
        public Behaviour collectibleSheen;
        [Header("Optional audio")]
        public AudioSource audioSource;
        public AudioClip openingSound, closingSound, lockedSound;
        [Tooltip("Play the opening SFX this many seconds before the lid starts moving.")]
        [Min(0f)] public float openingSoundLeadSeconds = 0.15f;
        [Header("Events")]
        public UnityEvent onOpening = new UnityEvent();
        public UnityEvent onOpened = new UnityEvent();
        public UnityEvent onClosing = new UnityEvent();
        public UnityEvent onClosed = new UnityEvent();
        public UnityEvent onLootGranted = new UnityEvent();
        public UnityEvent onLocked = new UnityEvent();
        [SerializeField] bool looted;
        [SerializeField] Quaternion closedRotation = Quaternion.identity;
        Coroutine motion;
        float fraction;
        bool targetOpen;
        public bool IsOpen => targetOpen && motion == null;
        public bool IsMoving => motion != null;
        public bool IsLooted => looted;
        public bool IsLocked => locked;
        public bool CanInteract => !IsMoving && (!requirePlayerInRange || (player && Vector3.Distance(player.position, transform.position) <= interactionDistance));
        public void ConfigureClosedPose(Quaternion q) { closedRotation = q; }
        void Awake()
        {
            if (!player) { try { var p = GameObject.FindGameObjectWithTag("Player"); if (p) player = p.transform; } catch (UnityException) {} }
            targetOpen = startsOpen; fraction = startsOpen ? 1f : 0f; ApplyPose(); RefreshSheen();
        }
        void Update()
        {
            if (!debugKeyboardE) return;
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame) Interact();
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.E)) Interact();
#endif
        }
        // Wire existing interaction system to this method. No global input is consumed by default.
        public void Interact()
        {
            if (!CanInteract) return;
            if (targetOpen) Close(); else Open();
        }
        public void InteractFrom(Transform actor) { if (actor) player = actor; Interact(); }
        public void Open()
        {
            if (locked) { Play(lockedSound); onLocked.Invoke(); return; }
            if (!hinge || targetOpen) return;
            Begin(true);
        }
        public void Close()
        {
            if (!hinge || !targetOpen || (looted && !allowCloseAfterLoot)) return;
            Begin(false);
        }
        public void Unlock() { locked = false; }
        public void Lock() { locked = true; }
        public void SetLooted(bool value) { looted = value; RefreshSheen(); }
        // Use from save/load code; does not grant loot or fire events.
        public void RestoreState(bool open, bool wasLooted)
        {
            if (motion != null) StopCoroutine(motion);
            motion = null; targetOpen = open; looted = wasLooted; fraction = open ? 1 : 0; ApplyPose(); RefreshSheen();
        }
        void Begin(bool open)
        {
            if (motion != null) StopCoroutine(motion);
            targetOpen = open; RefreshSheen();
            motion = StartCoroutine(Move(open));
        }
        IEnumerator Move(bool open)
        {
            float start = fraction, end = open ? 1f : 0f;
            float duration = Mathf.Max(.01f, (open ? openSeconds : closeSeconds) * Mathf.Abs(end-start));
            if (open)
            {
                Play(openingSound);
                onOpening.Invoke();
                float lead = Mathf.Max(0f, openingSoundLeadSeconds);
                float leadElapsed = 0f;
                while (leadElapsed < lead)
                {
                    yield return null;
                    leadElapsed += Time.deltaTime;
                }
            }
            else
            {
                Play(closingSound);
                onClosing.Invoke();
            }

            var curve = open ? openEase : closeEase;
            float elapsed = 0;
            while (elapsed < duration)
            {
                yield return null; elapsed += Time.deltaTime;
                fraction = Mathf.LerpUnclamped(start, end, curve.Evaluate(Mathf.Clamp01(elapsed/duration))); ApplyPose();
            }
            fraction = end; ApplyPose(); motion = null;
            if (open)
            {
                bool grant = !looted; looted = true; RefreshSheen();
                if (grant) onLootGranted.Invoke();
                onOpened.Invoke();
            }
            else { RefreshSheen(); onClosed.Invoke(); }
        }
        void ApplyPose() { if (hinge) hinge.localRotation = closedRotation * Quaternion.AngleAxis(openAngle * fraction, localOpenAxis.sqrMagnitude > 0 ? localOpenAxis.normalized : Vector3.right); }
        void RefreshSheen() { if (collectibleSheen) collectibleSheen.enabled = !looted && !targetOpen; }
        void Play(AudioClip clip)
        {
            if (clip == null)
                return;
            if (audioSource != null)
            {
                audioSource.ignoreListenerPause = true;
                audioSource.PlayOneShot(clip);
                return;
            }
            // Fallback when AudioSource was not assigned on the prefab.
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlaySFX(clip);
        }
        void OnDisable() { if (motion != null) { StopCoroutine(motion); motion = null; targetOpen = fraction >= .5f; fraction = targetOpen ? 1 : 0; ApplyPose(); } }
        void OnEnable() { RefreshSheen(); }
    }
}
