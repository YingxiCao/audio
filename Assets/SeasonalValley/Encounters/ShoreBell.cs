using System.Collections.Generic;
using UnityEngine;

// The riverside route may end in either season, depending on where the walk began.
[RequireComponent(typeof(TrailSoundStop))]
public sealed class ShoreBell : MonoBehaviour
{
    public Material timber;
    public Material bronze;
    public Vector3 HandlePosition => handle.position;
    public int RingCount { get; private set; }

    const float HandleHeight = .94f;
    const float RopeTop = 1.51f;
    const float RingTravel = .1f;
    TrailSoundStop station;
    ValleyWalk player;
    Transform frame, yoke, handle, rope, notice;
    AudioSource cue;
    TextMesh instruction;
    Mesh casting;
    bool leftDown, rightDown;
    int heldBy = -1;
    float grabHeight, pull, ringTime;

    void Start()
    {
        station = GetComponent<TrailSoundStop>();
        player = station.player;
        Vector3 ground = transform.position + Vector3.forward*1.65f;
        if (Physics.Raycast(ground + Vector3.up*2, Vector3.down, out var hit, 5, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            ground.y = hit.point.y;
        frame = Child(transform, "Riverside trail bell");
        frame.position = ground;

        for (int i = -1; i <= 1; i += 2) {
            Block(frame, "Larch upright", new Vector3(.11f,.92f,i*.38f), new Vector3(.105f,1.86f,.12f), timber);
            var brace = Block(frame, "Cross brace", new Vector3(.11f,1.71f,i*.26f), new Vector3(.07f,.36f,.075f), timber);
            brace.localRotation = Quaternion.Euler(-i*43,0,0);
        }
        Block(frame, "Lintel", new Vector3(.11f,1.90f,0), new Vector3(.15f,.12f,1.04f), timber);
        yoke = Child(frame,"Bell suspension");
        yoke.localPosition = new Vector3(.07f,1.84f,0);
        casting = MakeBell();
        var shell = Child(yoke,"Cast trail bell");
        shell.gameObject.AddComponent<MeshFilter>().sharedMesh = casting;
        shell.gameObject.AddComponent<MeshRenderer>().sharedMaterial = bronze;
        Block(yoke,"Clapper",new Vector3(0,-.29f,0),new Vector3(.047f,.11f,.047f),bronze);

        rope = Block(frame,"Bell cord",Vector3.zero,Vector3.one,timber);
        handle = Block(frame,"Pull handle",Vector3.zero,new Vector3(.047f,.045f,.18f),bronze);
        SetPull(0);

        notice = Child(frame,"Short route directions");
        notice.localPosition = new Vector3(.06f,1.43f,-.65f);
        instruction = notice.gameObject.AddComponent<TextMesh>();
        instruction.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        instruction.GetComponent<MeshRenderer>().sharedMaterial = instruction.font.material;
        instruction.anchor = TextAnchor.MiddleCenter;
        instruction.alignment = TextAlignment.Center;
        instruction.fontSize = 64;
        instruction.characterSize = .018f;
        instruction.color = new Color(1f,.96f,.81f);
        // TextMesh faces local -Z. The wood sits behind the letters.
        var board = Block(notice,"Trail plaque",Vector3.zero,Vector3.one,timber);
        board.localPosition = new Vector3(0,0,.024f);
        var lettering = instruction.GetComponent<MeshRenderer>();
        // Size the board for the longest message across the two seasons.
        instruction.text = "NEXT: WINTER\nPULL CORD / B / E";
        Vector3 size = lettering.localBounds.size;
        board.localScale = new Vector3(size.x+.09f,size.y+.08f,.03f);
        notice.gameObject.SetActive(false);

        cue = yoke.gameObject.AddComponent<AudioSource>();
        cue.playOnAwake = false;
        cue.loop = false;
        cue.spatialBlend = 1;
        cue.dopplerLevel = 0;
        cue.minDistance = 1.6f;
        cue.maxDistance = 25f;
        cue.volume = .67f;
        cue.clip = player.bell.clip;
    }

    static Transform Child(Transform parent,string label)
    {
        var child = new GameObject(label).transform;
        child.SetParent(parent,false);
        return child;
    }

    static Transform Block(Transform parent,string label,Vector3 location,Vector3 scale,Material material)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var collider = block.GetComponent<BoxCollider>();
        collider.enabled = false;
        Destroy(collider);
        block.name = label;
        block.transform.SetParent(parent,false);
        block.transform.localPosition = location;
        block.transform.localScale = scale;
        block.GetComponent<MeshRenderer>().sharedMaterial = material;
        return block.transform;
    }

    static Mesh MakeBell()
    {
        // Outside crown to lip, then back up the inside of the skirt.
        float[] radius = {.036f,.084f,.096f,.112f,.160f,.172f,.155f,.10f,.05f};
        float[] height = {0,-.055f,-.11f,-.205f,-.268f,-.293f,-.293f,-.21f,-.072f};
        const int sides = 12;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for(int j=0;j<sides;j++) {
            float angle=j*2*Mathf.PI/sides, next=(j+1)*2*Mathf.PI/sides;
            var a = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            var b = new Vector3(Mathf.Cos(next),0,Mathf.Sin(next));
            for(int i=0;i<radius.Length-1;i++) {
                int k=vertices.Count;
                vertices.Add(a*radius[i]+Vector3.up*height[i]);
                vertices.Add(b*radius[i]+Vector3.up*height[i]);
                vertices.Add(a*radius[i+1]+Vector3.up*height[i+1]);
                vertices.Add(b*radius[i+1]+Vector3.up*height[i+1]);
                triangles.Add(k); triangles.Add(k+1); triangles.Add(k+2);
                triangles.Add(k+1); triangles.Add(k+3); triangles.Add(k+2);
            }
        }
        var mesh = new Mesh { name="Cast bronze bell" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles,0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    void SetPull(float amount)
    {
        pull = amount;
        float height = HandleHeight-amount;
        handle.localPosition = new Vector3(.07f,height,0);
        rope.localPosition = new Vector3(.07f,(RopeTop+height)*.5f,0);
        rope.localScale = new Vector3(.017f,RopeTop-height,.017f);
    }

    void LateUpdate()
    {
        if (player.LegComplete || RingCount > 0) {
            bool finishedHere = RingCount > 0 && player.IsFinalLeg &&
                (player.eyes.transform.position - notice.position).sqrMagnitude < 36f;
            notice.gameObject.SetActive(finishedHere);
            if (finishedHere) {
                instruction.text = player.LeadsToNextChapter ? "SNOWBALL GAME" : "WALK COMPLETE";
                notice.rotation = Quaternion.LookRotation(notice.position-player.eyes.transform.position);
            }
            if (RingCount > 0) {
                float t = Time.time-ringTime;
                yoke.localRotation = Quaternion.Euler(20*Mathf.Sin(t*11)*Mathf.Exp(-2.3f*t),0,0);
                SetPull(Mathf.MoveTowards(pull,0,Time.deltaTime*.34f));
            }
            return;
        }
        var delta = player.eyes.transform.position - HandlePosition;
        float distanceSquared = delta.x*delta.x + delta.z*delta.z;
        bool show = distanceSquared < 36;
        notice.gameObject.SetActive(show);
        if (show) {
            notice.rotation = Quaternion.LookRotation(notice.position-player.eyes.transform.position);
            string message = player.LeadsToNextChapter ? "NEXT: SNOWBALL\nPULL CORD / B / E" :
                player.IsFinalLeg ? "FINISH WALK\nPULL CORD / B / E" :
                station.ice ? "NEXT: SUMMER\nPULL CORD / B / E" : "NEXT: WINTER\nPULL CORD / B / E";
            if (instruction.text != message) instruction.text = message;
        }
        if (distanceSquared<1.75f*1.75f && player.ShortFinishPressed && !station.IsHeld) {
            Ring();
            return;
        }
        ReadHand(false,ref leftDown);
        ReadHand(true,ref rightDown);
        if (heldBy == -1) SetPull(Mathf.MoveTowards(pull,0,Time.deltaTime*.7f));
    }

    void ReadHand(bool right,ref bool down)
    {
        int index = right ? 1 : 0;
        bool tracked = player.TryGetHand(right,out var pose,out var grip);
        bool previous = down;
        down = tracked && (down ? grip > .35f : grip >= .65f);
        bool inReach = tracked && Vector3.Distance(pose.position,HandlePosition) < .27f;
        if (down && !previous && heldBy==-1 && inReach && !station.IsHeld) {
            heldBy = index;
            grabHeight = pose.position.y + pull;
        }
        if (heldBy!=index) return;
        if (!down || !tracked || Vector3.Distance(pose.position,HandlePosition) > .48f) {
            heldBy = -1;
            return;
        }
        SetPull(Mathf.Clamp(grabHeight-pose.position.y,0,.16f));
        if (pull >= RingTravel) Ring();
    }

    void Ring()
    {
        if (RingCount>0 || !player.CompleteLeg(cue)) return;
        heldBy = -1;
        RingCount++;
        ringTime = Time.time;
        SetPull(RingTravel);
    }

    void OnDestroy()
    {
        if (casting) Destroy(casting);
    }
}
