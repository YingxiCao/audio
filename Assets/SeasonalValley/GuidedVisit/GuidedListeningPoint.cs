using UnityEngine;

// The guide sign and the clearing share one encounter, including the reader's side of the sign.
[RequireComponent(typeof(TrailSoundStop))]
public sealed class GuidedListeningPoint : MonoBehaviour
{
    public TextMesh plaque;
    public AudioSource farReply;
    public int Replies { get; private set; }
    public int FarReplies { get; private set; }
    public bool WaitingForStillness => phase == Phase.Waiting;

    enum Phase { Outside, Waiting, Call, FirstReturn, FarReturn, Finished }
    const float EntryRadius = 3.4f, LeaveRadius = 6.5f;
    const string IdleText = "Echo glen\nPause to call 'Hi!'";

    Phase phase;
    TrailSoundStop station;
    AudioSource bed;
    Transform blaze;
    Vector2 apron, clearing, stillOrigin;
    Vector3 blazeRest;
    Color originalInk;
    float stillSince, readyAt, bedFull;
    double firstReturnAt, farReturnAt, finishedAt, pulseAt;
    bool mixing, leftArea;

    static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);

    void Start()
    {
        station = GetComponent<TrailSoundStop>();
        var leftWall = transform.Find("Echo glen/Left reflection");
        var rightWall = transform.Find("Echo glen/Right reflection");
        if (!farReply && rightWall) farReply = rightWall.GetComponent<AudioSource>();
        if (!station.nearSound || !station.nearSound.clip || !station.reply || !station.reply.clip ||
            !farReply || !farReply.clip || farReply == station.reply || !leftWall || !rightWall) {
            Debug.LogError("Echo point needs the dry call and separate recorded returns at both glen walls.", this);
            enabled = false;
            return;
        }
        var marker = plaque ? plaque.transform : transform;
        if (plaque) {
            originalInk = plaque.color;
            if (marker.parent) blaze = marker.parent.Find("Ochre blaze");
        }
        if (blaze) blazeRest = blaze.localScale;
        var forward = Vector3.ProjectOnPlane(marker.forward, Vector3.up).normalized;
        var readingSpot = plaque ? marker.position - forward * 1.25f : marker.position;
        apron = Flat(readingSpot);
        clearing = Flat(transform.position);
        Vector3 standingEar = new Vector3(readingSpot.x, transform.position.y + 1.6f, readingSpot.z);
        Place(station.nearSound, standingEar, 1);
        // Wet stems already encode the loss on each reflection path. Calibrate
        // rolloff at the reading spot so Unity does not apply that loss twice.
        Place(station.reply, leftWall.position, Vector3.Distance(standingEar, leftWall.position));
        Place(farReply, rightWall.position, Vector3.Distance(standingEar, rightWall.position));
        if (station.player.ambience) bed = station.player.ambience.GetComponent<AudioSource>();
        Sign(IdleText, false);
    }

    static void Place(AudioSource source, Vector3 point, float referenceDistance)
    {
        source.transform.position = point;
        source.spatialBlend = 1;
        source.dopplerLevel = 0;
        source.spread = 0;
        source.reverbZoneMix = 0;
        source.priority = 48;
        source.volume = 1;
        source.pitch = 1;
        source.loop = false;
        source.playOnAwake = false;
        source.minDistance = Mathf.Max(1, referenceDistance);
        source.maxDistance = Mathf.Max(source.minDistance + 8, 3 * source.minDistance);
        source.rolloffMode = AudioRolloffMode.Linear;
    }

    void Sign(string message, bool active)
    {
        if (!plaque) return;
        plaque.text = message;
        plaque.color = active ? new Color(1f, .86f, .55f) : originalInk;
    }

    float DistanceSquared(Vector2 p)
    {
        Vector2 segment = clearing - apron;
        float t = Mathf.Clamp01(Vector2.Dot(p - apron, segment) / Mathf.Max(.01f, segment.sqrMagnitude));
        return (p - (apron + segment * t)).sqrMagnitude;
    }

    // Called by the existing station so shortcuts, counter and update timing have one owner.
    public bool Tick(Vector3 listener)
    {
        var here = Flat(listener);
        float distance = DistanceSquared(here), now = Time.time;
        if (phase == Phase.Outside)
        {
            if (distance > EntryRadius * EntryRadius || now < readyAt) return false;
            phase = Phase.Waiting;
            stillSince = now;
            stillOrigin = here;
            leftArea = false;
            Sign("Echo point\nHold still for 'Hi!'", true);
            if (blaze) blaze.localScale = new Vector3(blazeRest.x * 1.25f, blazeRest.y, blazeRest.z);
            return false;
        }

        bool away = distance > LeaveRadius * LeaveRadius;
        if (away && !leftArea) readyAt = now + 1.6f;
        leftArea = away;

        if (phase == Phase.Waiting)
        {
            if (away) { Restore(); return false; }
            // Head sway, leaning to look at a sign and snap turns do not count as walking away.
            if ((here - stillOrigin).sqrMagnitude > .55f * .55f)
            {
                stillOrigin = here;
                stillSince = now;
            }
            if (now - stillSince < .70f) return false;
            phase = Phase.Call;
            if (bed) { bedFull = bed.volume; mixing = true; }
            station.nearSound.transform.position = listener + station.player.eyes.transform.forward * .18f;
            // Schedule all three on the same audio clock so a long render frame
            // cannot move a reflection or make both replies arrive together.
            double callAt = AudioSettings.dspTime + .055;
            firstReturnAt = callAt + (station.ice ? .78 : .64);
            farReturnAt = callAt + (station.ice ? 1.72 : 1.40);
            finishedAt = System.Math.Max(callAt + station.nearSound.clip.length,
                System.Math.Max(firstReturnAt + station.reply.clip.length, farReturnAt + farReply.clip.length));
            pulseAt = callAt;
            station.nearSound.PlayScheduled(callAt);
            station.reply.PlayScheduled(firstReturnAt);
            farReply.PlayScheduled(farReturnAt);
            Sign("Hi!\nListen to the cliffs", true);
            return true;
        }

        double audioNow = AudioSettings.dspTime;
        if (phase == Phase.Call && audioNow >= firstReturnAt)
        {
            phase = Phase.FirstReturn;
            pulseAt = firstReturnAt;
            Replies++;
            Sign(station.ice ? "Hi...\nSnowy left wall" : "Hi...\nRocky left wall", true);
        }
        if (phase == Phase.FirstReturn && audioNow >= farReturnAt) {
            phase = Phase.FarReturn;
            pulseAt = farReturnAt;
            FarReplies++;
            Sign("Hi...\nFar right wall", true);
        }
        if (station.nearSound.isPlaying)
            station.nearSound.transform.position = listener + station.player.eyes.transform.forward * .18f;
        if (phase == Phase.FarReturn && audioNow >= finishedAt &&
            !station.nearSound.isPlaying && !station.reply.isPlaying && !farReply.isPlaying) {
            phase = Phase.Finished;
            Sign("Echo point\nFollow the trail", false);
        }
        bool sounding = phase != Phase.Finished;
        if (mixing && bed)
        {
            float target = sounding ? .68f * bedFull : bedFull;
            bed.volume = Mathf.MoveTowards(bed.volume, target, bedFull * Time.deltaTime * 1.1f);
            if (phase == Phase.Finished && Mathf.Approximately(bed.volume, bedFull)) mixing = false;
        }
        if (blaze)
        {
            float age = Mathf.Max(0, (float)(audioNow - pulseAt));
            float pulse = sounding ? .28f * Mathf.Exp(-2.7f * age) : 0;
            blaze.localScale = new Vector3(blazeRest.x * (1 + pulse), blazeRest.y, blazeRest.z);
        }
        if (phase == Phase.Finished && !mixing && away) Restore();
        return false;
    }

    void Restore()
    {
        if (mixing && bed) bed.volume = bedFull;
        mixing = false;
        if (blaze) blaze.localScale = blazeRest;
        if (plaque) Sign(IdleText, false);
        phase = Phase.Outside;
    }

    void OnDisable()
    {
        if (!station || phase == Phase.Outside) return;
        if (station.nearSound) station.nearSound.Stop();
        if (station.reply) station.reply.Stop();
        if (farReply) farReply.Stop();
        Restore();
    }
}
