using System.Collections.Generic;
using UnityEngine;

// Samples the same river cross sections used by the visible ice and open water.
[DisallowMultipleComponent]
public sealed class RiverFootContact : MonoBehaviour
{
    public MeshFilter river;
    public AudioClip waterStep, iceStep;
    public AudioSource boots;
    public bool winter;
    public bool InRiver { get; private set; }
    public int Entries { get; private set; }
    public int Steps { get; private set; }
    public AudioClip LastEntry { get; private set; }

    struct Section { public float z, west, westIce, eastIce, east; }
    Section[] sections;
    float level, lastContact;
    bool onIce;

    void Awake()
    {
        if (!river || !river.sharedMesh || !boots || !waterStep || !iceStep) { enabled=false; return; }
        var mesh=river.sharedMesh;
        level=mesh.bounds.center.y;
        var slices=new SortedDictionary<float,SortedSet<float>>();
        foreach(var vertex in mesh.vertices) {
            if(!slices.TryGetValue(vertex.z,out var xs)) slices.Add(vertex.z,xs=new SortedSet<float>());
            xs.Add(vertex.x);
        }
        sections=new Section[slices.Count];
        int i=0;
        foreach(var row in slices) {
            if(row.Value.Count!=4) { Debug.LogError("Unexpected river cross section",this); enabled=false; return; }
            float[] xs=new float[4];row.Value.CopyTo(xs);
            sections[i++]=new Section{z=row.Key,west=xs[0],westIce=xs[1],eastIce=xs[2],east=xs[3]};
        }
        enabled=sections.Length>1;
    }

    public void UpdateContact(Vector3 feet)
    {
        var p=river.transform.InverseTransformPoint(feet);
        bool inside=false, ice=false;
        if(p.z>=sections[0].z && p.z<=sections[sections.Length-1].z && p.y<=level+(InRiver?.35f:.19f)) {
            int low=0, high=sections.Length-1;
            while(high-low>1) {
                int mid=(low+high)/2;
                if(sections[mid].z<=p.z) low=mid; else high=mid;
            }
            var a=sections[low]; var b=sections[high];
            float t=Mathf.InverseLerp(a.z,b.z,p.z);
            float edge=InRiver?-.14f:.055f;
            inside=p.x>=Mathf.Lerp(a.west,b.west,t)+edge && p.x<=Mathf.Lerp(a.east,b.east,t)-edge;
            ice=winter && (p.x<=Mathf.Lerp(a.westIce,b.westIce,t) || p.x>=Mathf.Lerp(a.eastIce,b.eastIce,t));
        }
        if(inside) {
            onIce=ice;
            if(!InRiver) { Entries++; LastEntry=ice?iceStep:waterStep; Play(feet,LastEntry,.92f); }
        }
        InRiver=inside;
    }

    public void Step(Vector3 feet)
    {
        if(Time.time-lastContact<.27f) return;
        Steps++;
        Play(feet,onIce?iceStep:waterStep,onIce?.54f:.47f);
    }

    void Play(Vector3 feet,AudioClip clip,float gain)
    {
        lastContact=Time.time;
        boots.transform.position=feet+Vector3.up*.08f;
        boots.pitch=UnityEngine.Random.Range(.96f,1.04f);
        boots.PlayOneShot(clip,gain);
    }
}
