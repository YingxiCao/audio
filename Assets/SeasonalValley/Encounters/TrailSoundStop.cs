using System.Collections;
using UnityEngine;

public sealed class TrailSoundStop : MonoBehaviour
{
    public enum EventKind { Brush, Chimes, Listen, Stone }
    public EventKind kind;
    public ValleyWalk player;
    public AudioSource nearSound, reply;
    public AudioClip openWaterImpact;
    public MeshFilter waterSurface;
    public Transform movingProp, impactPoint, hint;
    public float radius=3;
    public bool ice;
    bool armed=true,active;
    float readyAt,still;
    Vector3 stillOrigin;
    RiverStoneGrab grab;
    GuidedListeningPoint guidedListen;
    public Vector3 PickupPosition => movingProp.parent.position + Vector3.up*.75f;
    public bool IsHeld => grab != null && grab.IsHeld;
    public bool IsFlying => grab != null && grab.IsFlying;
    public int Activations {get;private set;}
    void Start(){
        if(hint)hint.gameObject.SetActive(false);
        if(kind==EventKind.Stone) grab = new RiverStoneGrab(this);
        if(kind==EventKind.Listen) guidedListen = GetComponent<GuidedListeningPoint>();
    }
    void LateUpdate()
    {
        if (guidedListen && guidedListen.isActiveAndEnabled)
        {
            if (guidedListen.Tick(player.eyes.transform.position)) Activations++;
            return;
        }
        Vector3 here=player.eyes.transform.position;here.y=0;
        Vector3 center=transform.position;center.y=0;
        float range=(here-center).magnitude;
        if(range>radius+1.6f){armed=true;still=0;stillOrigin=here;}
        bool inside=range<=radius, available=inside&&!active&&Time.time>=readyAt;
        if(grab != null){
            if(grab.Tick(inside,available,active)) Activations++;
            available &= !grab.Busy;
        }
        if(hint){hint.gameObject.SetActive(available);if(available)hint.rotation=Quaternion.LookRotation(hint.position-player.eyes.transform.position);}
        if(!available || (!armed && kind!=EventKind.Stone))return;
        if(kind==EventKind.Stone){if(!player.InteractPressed)return;}
        if(kind==EventKind.Listen){
            if((here-stillOrigin).sqrMagnitude>.18f){still=0;stillOrigin=here;}
            still+=Time.deltaTime;if(still<1.8f)return;
        }
        armed=false;active=true;Activations++;StartCoroutine(Perform());
    }
    IEnumerator Perform()
    {
        if(kind==EventKind.Stone){
            grab.SetShortcutEmitter();
            var stone=movingProp;var start=stone.parent.position+Vector3.up*.76f;
            var end=impactPoint.position;stone.gameObject.SetActive(true);
            for(float t=0;t<1;t+=Time.deltaTime/.73f){
                stone.position=Vector3.Lerp(start,end,t)+Vector3.up*(4*t*(1-t)*1.05f);
                stone.Rotate(0,260*Time.deltaTime,320*Time.deltaTime);yield return null;
            }
            stone.position=end;nearSound.pitch=Random.Range(.92f,1.10f);nearSound.Play();
            if(ice){
                var dir=Vector3.ProjectOnPlane(end-start,Vector3.up).normalized;
                for(float t=0;t<1;t+=Time.deltaTime/.52f){stone.position=end+dir*.6f*(1-(1-t)*(1-t));yield return null;}
            }
            stone.gameObject.SetActive(false);readyAt=Time.time+1.8f;
        }else{
            nearSound.pitch=Random.Range(.94f,1.06f);nearSound.Play();
            if(kind==EventKind.Listen){yield return new WaitForSeconds(1.25f);reply.Play();}
            if(movingProp){
                var rest=movingProp.localRotation;float duration=kind==EventKind.Chimes?1.9f:.85f;
                for(float t=0;t<duration;t+=Time.deltaTime){movingProp.localRotation=rest*Quaternion.Euler(0,0,Mathf.Sin(15*t)*11*Mathf.Exp(-2.4f*t));yield return null;}
                movingProp.localRotation=rest;
            }
            readyAt=Time.time+(kind==EventKind.Listen?15:7);
        }
        active=false;
    }
}
