using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class ValleyWalk : MonoBehaviour
{
    public Camera eyes;
    [SerializeField] GameObject leftGlovePrefab;
    [SerializeField] GameObject rightGlovePrefab;
    public Transform trailEnd;
    public AudioSource footsteps, bell;
    public string otherSeason;
    [Tooltip("Optional full build scene path to enter after this valley, including .unity.")]
    public string nextChapterScene;
    public SeasonalAmbience ambience;
    CharacterController body;
    RiverFootContact riverFeet;
    const float TrailSpeed = 6.3f;
    const float FastSpeed = 8f;
    const float Acceleration = 16f;
    float pitch, gravity, stride, travelSpeed;
    bool arrived;
    ValleyQuestTracking quest;
    Vector3 entrance;
    static string expectedSeason;
    bool secondWalk;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetVisit() { expectedSeason = null; }

    public bool InteractPressed => (quest != null && quest.InteractPressed) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
    public bool ShortFinishPressed => (quest != null && quest.RingPressed) || (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame);
    public bool LeadsToNextChapter => !string.IsNullOrEmpty(nextChapterScene);
    public bool IsFinalLeg => secondWalk || LeadsToNextChapter;
    public bool LegComplete => arrived;
    public bool TryGetHand(bool rightHand, out Pose worldPose, out float grip)
    {
        if (quest != null) return quest.TryGetHand(rightHand, out worldPose, out grip);
        worldPose = Pose.identity;
        grip = 0;
        return false;
    }
    void Start()
    {
        body = GetComponent<CharacterController>();
        riverFeet = GetComponent<RiverFootContact>();
        entrance = transform.position;
        quest = new ValleyQuestTracking(body, eyes, leftGlovePrefab, rightGlovePrefab);
        secondWalk = expectedSeason == gameObject.scene.name;
        expectedSeason = null;
        bell.PlayDelayed(1f);
    }

    void Update()
    {
        bool usingHeadset = quest.Read(out var move, out var roomMotion);
        float boost = usingHeadset ? quest.SpeedBoost : 0;
        if (!usingHeadset)
        {
            var keys = Keyboard.current;
            if (keys != null)
            {
                move.x = (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0);
                move.y = (keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1 : 0) - (keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1 : 0);
                boost = keys.shiftKey.isPressed ? 1 : 0;
                transform.Rotate(0, ((keys.rightArrowKey.isPressed ? 1 : 0)-(keys.leftArrowKey.isPressed ? 1 : 0))*70*Time.deltaTime,0);
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var delta=mouse.delta.ReadValue();
                transform.Rotate(0,delta.x*.13f,0);
                pitch=Mathf.Clamp(pitch-delta.y*.13f,-70,70);
                eyes.transform.localRotation=Quaternion.Euler(pitch,0,0);
            }
        }
        if (arrived && (!IsFinalLeg || LeadsToNextChapter)) move = Vector2.zero;
        Vector3 previous = transform.position;
        var forward = Vector3.ProjectOnPlane(eyes.transform.forward,Vector3.up).normalized;
        var direction = Vector3.ClampMagnitude(forward*move.y + Vector3.Cross(Vector3.up,forward)*move.x,1);
        float requestedSpeed = direction.magnitude * Mathf.Lerp(TrailSpeed, FastSpeed, boost);
        travelSpeed = requestedSpeed > 0 ? Mathf.MoveTowards(travelSpeed, requestedSpeed, Acceleration * Time.deltaTime) : 0;
        gravity = body.isGrounded ? -2 : Mathf.Max(-18,gravity - 15*Time.deltaTime);
        body.Move(roomMotion + (travelSpeed * direction.normalized + Vector3.up * gravity) * Time.deltaTime);
        Vector3 soles = body.bounds.center - Vector3.up * body.bounds.extents.y;
        if (riverFeet && riverFeet.enabled) riverFeet.UpdateContact(soles);
        stride += Vector3.ProjectOnPlane(transform.position-previous,Vector3.up).magnitude;
        float strideLength = Mathf.Lerp(.98f, 2.8f, Mathf.InverseLerp(1.9f, FastSpeed, travelSpeed));
        if (stride > strideLength && body.isGrounded) {
            stride=0;
            if (riverFeet && riverFeet.enabled && riverFeet.InRiver) riverFeet.Step(soles);
            else { footsteps.pitch=Random.Range(.92f,1.08f); footsteps.Play(); }
        }
        if (transform.position.y < -8) { body.enabled=false; transform.position=entrance; gravity=0; body.enabled=true; }
        if (!arrived && FlatDistance(eyes.transform,trailEnd)<4.6f) CompleteLeg();
    }
    float? previousListenerVolume;
    void OnEnable()
    {
        Application.onBeforeRender += OnBeforeRenderGloves;
        string sceneName = gameObject.scene.name;
        if (sceneName == "exhibit2sum_Guided" || sceneName == "exhibit2win_Guided")
        {
            previousListenerVolume = AudioListener.volume;
            AudioListener.volume *= 0.6f;
        }
    }
    void LateUpdate() => quest?.RefreshGloves(processUI: true);
    void OnBeforeRenderGloves() => quest?.RefreshGloves(processUI: false);
    void OnDisable()
    {
        Application.onBeforeRender -= OnBeforeRenderGloves;
        if (previousListenerVolume.HasValue)
        {
            AudioListener.volume = previousListenerVolume.Value;
            previousListenerVolume = null;
        }
        quest?.HideGloves();
    }
    void OnDestroy() { quest?.Dispose(); }

    static float FlatDistance(Transform a,Transform b) => Vector3.ProjectOnPlane(a.position-b.position,Vector3.up).magnitude;
    public bool CompleteLeg(AudioSource localBell = null)
    {
        if (arrived) return false;
        bool changesSeason = !IsFinalLeg;
        if (changesSeason || LeadsToNextChapter)
        {
            string directory = Path.GetDirectoryName(gameObject.scene.path).Replace('\\', '/');
            string path = changesSeason ? directory + "/" + otherSeason + ".unity" : nextChapterScene;
            int destination = SceneUtility.GetBuildIndexByScenePath(path);
            if (destination < 0)
            {
                Debug.LogError("Trail destination is missing from the build scene list: " + path, this);
                return false;
            }
            if (!ValleySceneTransition.Begin(destination, changesSeason ? ambience : null)) return false;
            expectedSeason = changesSeason ? otherSeason : null;
        }
        arrived = true;
        var cue = localBell ? localBell : bell;
        bell.Stop();
        cue.loop = false;
        cue.Play();
        return true;
    }
}
