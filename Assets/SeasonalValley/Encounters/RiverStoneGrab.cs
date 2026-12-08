using UnityEngine;

// Uses the existing station stone for both the accessible button toss and a freehand throw.
internal sealed class RiverStoneGrab
{
    enum Phase { Ready, Held, Flying, Settled }
    readonly TrailSoundStop station;
    readonly Transform stone;
    readonly Quaternion restRotation;
    readonly Hand left, right;
    readonly Transform sound;
    readonly MeshCollider ledgeCollider;
    readonly RaycastHit[] contacts = new RaycastHit[12];
    readonly Vector3[] waterVertices;
    readonly int[] shallows, current;
    readonly Bounds waterBounds;
    readonly Transform water;
    readonly TextMesh label;
    string currentHint;
    Phase phase;
    Hand owner;
    Vector3 lastLocal, handVelocity, velocity;
    float airborne, settleTime;
    bool sliding;

    Vector3 PickupPosition => station.PickupPosition;
    public bool IsHeld => phase == Phase.Held;
    public bool IsFlying => phase == Phase.Flying;
    public bool Busy => phase != Phase.Ready;

    sealed class Hand
    {
        public bool tracked, pressed, near;
        public Pose pose;
        readonly bool right;
        bool down;

        public Hand(bool right)
        {
            this.right = right;
        }
        public void Sample(ValleyWalk player, Vector3 pickup)
        {
            tracked = player.TryGetHand(right, out pose, out float grip);
            pressed = tracked && !down && grip >= .65f;
            down = tracked && (down ? grip > .35f : grip >= .65f);
            near = tracked && (pose.position - pickup).sqrMagnitude <= .29f * .29f;
        }
        public bool Released => !down;
    }

    static Transform DuplicateMesh(Transform parent, Transform source, string name)
    {
        var piece = new GameObject(name);
        piece.transform.SetParent(parent, false);
        piece.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
        piece.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
        return piece.transform;
    }

    public RiverStoneGrab(TrailSoundStop stop)
    {
        station = stop;
        stone = stop.movingProp;
        restRotation = stone.rotation;
        sound = stop.nearSound.transform;
        label = stop.hint.GetComponent<TextMesh>();
        left = new Hand(false);
        right = new Hand(true);
        // A single broad boulder brings the loose pebble within seated reach.
        var ledge = DuplicateMesh(stone.parent, stone, "Riverbank boulder");
        ledge.localScale = new Vector3(3.35f, 8.0f, 3.6f);
        float top = stone.GetComponent<MeshFilter>().sharedMesh.bounds.max.y * ledge.localScale.y;
        ledge.position = PickupPosition - Vector3.up * (top + .04f);
        ledge.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        ledgeCollider = ledge.gameObject.AddComponent<MeshCollider>();
        ledgeCollider.sharedMesh = ledge.GetComponent<MeshFilter>().sharedMesh;
        Physics.IgnoreCollision(ledgeCollider, stop.player.GetComponent<CharacterController>());
        var baseRock = DuplicateMesh(stone.parent, stone, "Boulder foot");
        baseRock.localPosition = new Vector3(.025f, .14f, -.018f);
        baseRock.localScale = new Vector3(3.5f, 6.3f, 3.7f);
        if (stop.waterSurface) {
            water = stop.waterSurface.transform;
            var mesh = stop.waterSurface.sharedMesh;
            waterBounds = mesh.bounds;
            waterVertices = mesh.vertices;
            // The authored river mesh uses its first material for the two shore margins.
            shallows = mesh.GetTriangles(0);
            current = mesh.GetTriangles(1);
        }
        stone.gameObject.SetActive(false);
    }

    void Hint(string value)
    {
        if (label && value != currentHint) { label.text = value; currentHint = value; }
    }

    // Returns true on a deliberate grip release. Losing tracking puts the stone back.
    public bool Tick(bool inside, bool available, bool shortcutBusy)
    {
        var pickup = PickupPosition;
        left.Sample(station.player, pickup);
        right.Sample(station.player, pickup);
        if (shortcutBusy) return false;
        float dt = Time.deltaTime;
        switch (phase) {
            case Phase.Held:
                if (!owner.tracked) { Reset(); return false; }
                stone.SetPositionAndRotation(owner.pose.position, owner.pose.rotation);
                var rig = station.player.transform;
                var local = rig.InverseTransformPoint(owner.pose.position);
                if (dt > .0001f) {
                    var instantaneous = Vector3.ClampMagnitude((local-lastLocal)/dt, 12f);
                    handVelocity = Vector3.Lerp(handVelocity, instantaneous, 1-Mathf.Exp(-24*dt));
                }
                lastLocal = local;
                if (!owner.Released) return false;
                velocity = rig.TransformDirection(handVelocity);
                owner = null;
                phase = Phase.Flying;
                airborne = 0;
                return true;
            case Phase.Flying:
                Fly(dt);
                return false;
            case Phase.Settled:
                if (sliding) {
                    stone.position += velocity * dt;
                    velocity *= Mathf.Exp(-8f*dt);
                }
                if (Time.time >= settleTime) Reset();
                return false;
        }
        bool tracked = left.tracked || right.tracked;
        bool show = inside && available && tracked;
        if (stone.gameObject.activeSelf != show) stone.gameObject.SetActive(show);
        if (show) stone.SetPositionAndRotation(pickup, restRotation);
        Hint(tracked ? "TRIGGER: PICK UP\nRELEASE TO THROW" : "A / CLICK\nTOSS STONE");
        if (!show) return false;
        if (left.near && left.pressed) owner = left;
        if (right.near && right.pressed && (owner == null ||
            (right.pose.position-pickup).sqrMagnitude < (left.pose.position-pickup).sqrMagnitude)) owner = right;
        if (owner == null) return false;
        lastLocal = station.player.transform.InverseTransformPoint(owner.pose.position);
        handVelocity = Vector3.zero;
        stone.SetPositionAndRotation(owner.pose.position, owner.pose.rotation);
        phase = Phase.Held;
        return false;
    }

    void Reset()
    {
        phase = Phase.Ready;
        owner = null;
        stone.SetPositionAndRotation(PickupPosition, restRotation);
        stone.gameObject.SetActive(false);
    }

    public void SetShortcutEmitter() => sound.position = station.impactPoint.position;

    void Fly(float dt)
    {
        airborne += dt;
        Vector3 start = stone.position;
        Vector3 next = start + velocity*dt + .5f*Physics.gravity*dt*dt;
        velocity += Physics.gravity*dt;
        Vector3 travel = next-start;
        float distance = travel.magnitude;
        if (distance < .00001f) return;
        float closest = float.PositiveInfinity;
        Vector3 contact = next;
        int surface = -1; // 0 for ground, 1 for water, 2 for ice.
        if (ledgeCollider.Raycast(new Ray(start,travel/distance), out var ledgeHit,distance)) {
            closest = ledgeHit.distance;
            contact = ledgeHit.point + ledgeHit.normal*.025f;
            surface = 0;
        }
        int count = Physics.RaycastNonAlloc(start, travel/distance, contacts, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i=0; i<count; i++) {
            var hit = contacts[i];
            if (hit.distance >= closest || hit.collider.transform.IsChildOf(station.player.transform)) continue;
            closest = hit.distance;
            contact = hit.point + hit.normal*.025f;
            surface = 0;
        }
        if (water && RiverContact(start,next,out var riverPoint,out bool shore) &&
            Vector3.Distance(riverPoint,start) < closest) {
            contact = riverPoint + Vector3.up*.02f;
            surface = shore && station.ice ? 2 : 1;
        }
        if (surface >= 0) { Land(contact, surface); return; }
        if (airborne > 4 || next.y < -10) { Reset(); return; }
        stone.position = next;
        stone.Rotate(180*dt, 75*dt, 220*dt, Space.Self);
    }

    bool RiverContact(Vector3 from, Vector3 to, out Vector3 point, out bool shore)
    {
        point = Vector3.zero;
        shore = false;
        Vector3 a = water.InverseTransformPoint(from), b = water.InverseTransformPoint(to);
        float height = waterBounds.center.y;
        if (a.y < height || b.y > height || a.y <= b.y) return false;
        Vector3 p = Vector3.Lerp(a,b,(a.y-height)/(a.y-b.y));
        if (p.x<waterBounds.min.x || p.x>waterBounds.max.x || p.z<waterBounds.min.z || p.z>waterBounds.max.z) return false;
        shore = InsideSurface(p,shallows);
        if (!shore && !InsideSurface(p,current)) return false;
        point = water.TransformPoint(p);
        return true;
    }

    bool InsideSurface(Vector3 p, int[] indices)
    {
        for (int i=0; i<indices.Length; i+=3) {
            Vector3 a=waterVertices[indices[i]], b=waterVertices[indices[i+1]], c=waterVertices[indices[i+2]];
            float ab=Side(a,b,p), bc=Side(b,c,p), ca=Side(c,a,p);
            if ((ab>=0 && bc>=0 && ca>=0) || (ab<=0 && bc<=0 && ca<=0)) return true;
        }
        return false;
    }
    static float Side(Vector3 a, Vector3 b, Vector3 p) => (b.x-a.x)*(p.z-a.z)-(b.z-a.z)*(p.x-a.x);

    void Land(Vector3 point, int surface)
    {
        stone.position = point;
        sound.position = point;
        var clip = surface==2 ? station.nearSound.clip : surface==1 ? station.openWaterImpact : station.player.footsteps.clip;
        if (clip) {
            float strength = Mathf.InverseLerp(1.5f, 8f, velocity.magnitude);
            float gain = Mathf.Lerp(.36f, 1f, strength);
            station.nearSound.pitch = Mathf.Lerp(1.04f, .96f, strength) * Random.Range(.98f, 1.02f);
            station.nearSound.PlayOneShot(clip, surface==0 ? .38f : gain);
        }
        if (surface==1) stone.gameObject.SetActive(false);
        sliding = surface==2;
        velocity = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(velocity,Vector3.up), 1.8f);
        phase = Phase.Settled;
        settleTime = Time.time + .8f;
    }
}
