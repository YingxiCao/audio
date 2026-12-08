using System.Collections;
using UnityEngine;

public sealed class HareEncounter : MonoBehaviour
{
    public Transform listener, body, head, leftEar, rightEar;
    public Transform[] forelegs, haunches, feet, shelters;
    public MeshCollider terrain;
    public AudioSource brush, paws;
    public AudioClip footfall;
    Vector3 bodyRest;
    Quaternion headRest, earL, earR;
    Quaternion[] foreRest, hipRest, footRest;
    float alert, nextEscape, previousRange, closeSpeed;
    bool moving;
    int flights;
    public bool IsMoving => moving;
    public int Flights => flights;

    static Quaternion[] Rotations(Transform[] parts)
    {
        var values=new Quaternion[parts.Length];
        for(int i=0;i<values.Length;i++)values[i]=parts[i].localRotation;
        return values;
    }
    void Awake()
    {
        bodyRest=body.localPosition;headRest=head.localRotation;
        earL=leftEar.localRotation;earR=rightEar.localRotation;
        foreRest=Rotations(forelegs);hipRest=Rotations(haunches);footRest=Rotations(feet);
        previousRange=Vector3.Distance(listener.position,transform.position);
    }
    static Vector3 Flat(Vector3 p)=>new Vector3(p.x,0,p.z);
    void Update()
    {
        var offset=Flat(listener.position-transform.position);
        float range=offset.magnitude,dt=Time.deltaTime;
        if(dt<.0001f)return;
        closeSpeed=Mathf.Lerp(closeSpeed,(previousRange-range)/dt,1-Mathf.Exp(-6*dt));previousRange=range;
        if(moving||range>40)return;
        float t=Time.time;
        alert=Mathf.MoveTowards(alert,Mathf.InverseLerp(12,6,range),dt*1.7f);
        float graze=(1-alert)*(.5f+.5f*Mathf.Sin(t*1.85f));
        body.localPosition=bodyRest+Vector3.up*(.008f*Mathf.Sin(t*3.1f)-.025f*graze);
        var local=transform.InverseTransformDirection(offset);
        float yaw=Mathf.Clamp(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,-48,48);
        head.localRotation=headRest*Quaternion.Euler(graze*26-alert*13,yaw*alert,2*Mathf.Sin(t*1.3f));
        leftEar.localRotation=earL*Quaternion.Euler(16*graze,alert*yaw*.38f,-6*Mathf.Pow(Mathf.Max(0,Mathf.Cos(t*2.05f)),16));
        rightEar.localRotation=earR*Quaternion.Euler(12*graze,alert*yaw*.52f,9*Mathf.Pow(Mathf.Max(0,Mathf.Sin(t*2.7f)),14));
        if(t>=nextEscape && (range<3.5f || (range<6.7f && closeSpeed>.68f)))StartCoroutine(Flee());
    }
    Vector3 Ground(Vector3 p)
    {
        if(terrain.Raycast(new Ray(p+Vector3.up*12,Vector3.down),out var h,25))p.y=h.point.y;
        return p;
    }
    void Legs(float front,float hip,float ankle)
    {
        for(int i=0;i<2;i++){
            forelegs[i].localRotation=foreRest[i]*Quaternion.Euler(front,0,0);
            haunches[i].localRotation=hipRest[i]*Quaternion.Euler(hip,0,0);
            feet[i].localRotation=footRest[i]*Quaternion.Euler(ankle,0,0);
        }
    }
    IEnumerator Flee()
    {
        moving=true;flights++;
        Vector3 start=transform.position;Transform dest=null;float best=float.NegativeInfinity;
        foreach(var spot in shelters){
            float dist=Flat(spot.position-start).magnitude;if(dist<3)continue;
            float score=Flat(spot.position-listener.position).magnitude-.32f*dist;
            if(score>best){best=score;dest=spot;}
        }
        if(!dest){moving=false;yield break;}
        brush.pitch=Random.Range(.94f,1.08f);brush.Play();
        var heading=Flat(dest.position-start).normalized;
        var side=Vector3.Cross(Vector3.up,heading)*.40f*(flights%2==0?-1:1);
        int bounds=Mathf.Max(3,Mathf.CeilToInt(Flat(dest.position-start).magnitude/1.40f));
        for(int j=0;j<bounds;j++){
            var from=transform.position;float frac=(j+1f)/bounds;
            var to=Ground(Vector3.Lerp(start,dest.position,frac)+side*Mathf.Sin(Mathf.PI*frac));
            var facing=Quaternion.LookRotation(Flat(to-from));
            float wait=j==0?.25f:.085f;
            for(float u=0;u<1;u+=Time.deltaTime/wait){
                transform.rotation=Quaternion.Slerp(transform.rotation,facing,1-Mathf.Exp(-Time.deltaTime*17));
                body.localPosition=bodyRest+Vector3.down*(.045f*u);
                head.localRotation=Quaternion.Slerp(head.localRotation,headRest,Time.deltaTime*12);Legs(12*u,-21*u,33*u);yield return null;
            }
            float height=.17f+.09f*Mathf.Sin((j+1)*1.7f)*.5f+(j==0?.06f:0);
            float duration=.28f+.04f*Mathf.Sin(j);
            for(float u=0;u<1;u+=Time.deltaTime/duration){
                float arc=4*u*(1-u);
                transform.SetPositionAndRotation(Vector3.Lerp(from,to,u)+Vector3.up*(height*arc),facing);
                body.localPosition=bodyRest+Vector3.down*.025f*(1-arc);
                body.localRotation=Quaternion.Euler(Mathf.Lerp(-12,11,u),0,0);
                float extend=Mathf.Sin(u*Mathf.PI);
                Legs(Mathf.Lerp(35,-26,u),35*extend-14,Mathf.Lerp(38,-25,u));
                leftEar.localRotation=earL*Quaternion.Euler(-27*arc,0,0);
                rightEar.localRotation=earR*Quaternion.Euler(-31*arc,4,0);
                yield return null;
            }
            transform.position=to;body.localRotation=Quaternion.identity;
            paws.pitch=Random.Range(1.12f,1.38f);paws.PlayOneShot(footfall,j==0?.60f:.42f);
        }
        Legs(0,0,0);body.localPosition=bodyRest;nextEscape=Time.time+2.2f;
        moving=false;
    }
}
