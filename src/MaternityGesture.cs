#if VG_WARDROBE
using System;
using System.Collections.Generic;
using NSMedieval.View;
using UnityEngine;

namespace VillageGenerations
{
    // An optional three-joint overlay for the dress. Never write into a native
    // bone, animator controller, tool, weapon socket or movement controller.
    internal sealed class MaternityGesture : MonoBehaviour
    {
        private HumanoidView view;
        private Animator animator;
        private SkinnedMeshRenderer garment;
        private Transform[] native,posed;
        private Transform shoulder,elbow,wrist,spine,upperProxy,lowerProxy,handProxy;
        private Matrix4x4 toSpine;
        private Quaternion handBasis;
        private Vector3 restWrist,restDirection;
        private readonly List<AnimatorClipInfo> clips=new List<AnimatorClipInfo>(6);
        private readonly Dictionary<AnimationClip,int> kinds=new Dictionary<AnimationClip,int>();
        private bool linked,ready;
        private float nextSample,goal,amount;

        internal void Bind(HumanoidView owner,SkinnedMeshRenderer cloth,Transform[] bones,bool late,int size)
        {
            view=owner;
            animator=view.GetComponentInChildren<Animator>(true);
            if(animator==null)return;
            int up=Array.FindIndex(bones,t=>t!=null && t.name=="B_L_UpperArm");
            int low=Array.FindIndex(bones,t=>t!=null && t.name=="B_L_Forearm");
            int end=Array.FindIndex(bones,t=>t!=null && t.name=="B_L_Hand");
            int root=Array.FindIndex(bones,t=>t!=null && t.name=="B_Spine");
            if(up<0 || low<0 || end<0 || root<0)return;
            var rest=new List<Matrix4x4>(bones.Length);
            cloth.sharedMesh.GetBindposes(rest);
            if(rest.Count!=bones.Length)return;
            garment=cloth;
            native=bones;posed=(Transform[])bones.Clone();
            shoulder=bones[up];elbow=bones[low];wrist=bones[end];spine=bones[root];
            Transform Proxy(int i)
            {
                var joint=new GameObject("VG_Gesture_"+bones[i].name).transform;
                joint.SetParent(transform,false);
                posed[i]=joint;
                return joint;
            }
            upperProxy=Proxy(up);lowerProxy=Proxy(low);handProxy=Proxy(end);
            toSpine=rest[root];
            var axis=(rest[end].inverse.MultiplyPoint3x4(Vector3.zero)-rest[up].inverse.MultiplyPoint3x4(Vector3.zero)).normalized;
            handBasis=Quaternion.Inverse(Quaternion.LookRotation(rest[end].MultiplyVector(axis),rest[end].MultiplyVector(Vector3.forward)));
            restWrist=new Vector3(-.106f-(size-1)*.008f,1.036f,(late?.208f:.169f)+(size-1)*.011f);
            restDirection=new Vector3(.84f,-.41f,late?.43f:.31f).normalized;
            ready=true;
        }

        // Check the existing animator layers a few times per second while visible.
        // Unknown gestures, combat, work and carrying keep their native arm motion.
        private float Allowed()
        {
            var h=view.HumanoidInstance;
            if(h==null || h.HasDisposed || h.IsSleeping || view.IsDrafting || h.IsWorking || h.IsEating ||
                (view.BodyPreview!=null && view.BodyPreview.IsWeaponVisible && h.HasWeapon()))return 0;
            bool rest=false,walk=false;
            int layers=animator.layerCount;
            for(int i=0;i<layers;i++)
            {
                if(i>0 && animator.GetLayerWeight(i)<.03f)continue;
                if(animator.GetCurrentAnimatorClipInfoCount(i)==0)continue;
                animator.GetCurrentAnimatorClipInfo(i,clips);
                foreach(var info in clips)
                {
                    if(info.weight<.03f)continue;
                    var clip=info.clip;
                    if(clip==null)continue;
                    if(!kinds.TryGetValue(clip,out int kind))
                    {
                        switch(clip.name)
                        {
                            case "Idle":case "Unarmed-Idle":kind=1;break;
                            case "WalkForward-rw":kind=2;break;
                            case "Empty":case "empty":case "Blank":kind=0;break;
                            default:kind=-1;break;
                        }
                        kinds[clip]=kind;
                    }
                    if(kind<0)return 0;
                    rest|=kind==1;
                    walk|=kind==2;
                }
            }
            return walk || rest?1f:0f;
        }

        private void LateUpdate()
        {
            if(!ready)return;
            try
            {
                if(garment==null || !garment.isVisible || view==null || animator==null || !animator.isActiveAndEnabled ||
                    !animator.isInitialized || shoulder==null || elbow==null || wrist==null || spine==null)
                {
                    ResetPose();
                    return;
                }
                if(Time.unscaledTime>=nextSample)
                {
                    nextSample=Time.unscaledTime+.14f;
                    goal=Allowed();
                }
                amount=Mathf.MoveTowards(amount,goal,Mathf.Min(.05f,Time.unscaledDeltaTime)*(goal>0?2.45f:6.5f));
                if(amount>0 || linked)ApplyPose(amount);
            }
            catch(Exception e)
            {
                enabled=false;
                Plugin.Instance?.LogPatchError("Maternity pose disabled: "+e.GetBaseException().Message);
            }
        }

        private void ResetPose()
        {
            if(linked && garment!=null)garment.bones=native;
            linked=false;amount=goal=nextSample=0;
        }
        private void OnDisable(){ResetPose();}

        // Solve in world space with the current lengths of both arm segments.
        // The elbow pole points outward and the hand travels in front of the
        // clothing on its way from the normal swinging pose to the resting pose.
        private void ApplyPose(float blend)
        {
            if(blend<=0f){ResetPose();return;}
            var skin=spine.localToWorldMatrix*toSpine;
            var a=shoulder.position;var b=elbow.position;var c=wrist.position;
            float upper=(a-b).magnitude,lower=(c-b).magnitude;
            if(upper<.01f || lower<.01f){ResetPose();return;}
            float t=blend*blend*(3f-2f*blend);
            var target=Vector3.Lerp(c,skin.MultiplyPoint3x4(restWrist),t)
                +skin.MultiplyVector(Vector3.forward)*(.34f*t*(1f-t));
            var delta=target-a;
            float d=Mathf.Clamp(delta.magnitude,Mathf.Abs(upper-lower)+.001f,upper+lower-.0001f);
            Vector3 line=delta.normalized;
            float x=(upper*upper-lower*lower+d*d)/(2f*d);
            float h=Mathf.Sqrt(Mathf.Max(0,upper*upper-x*x));
            Vector3 guide=Vector3.ProjectOnPlane(skin.MultiplyVector(new Vector3(-.53f,-.82f,-.65f)),line).normalized;
            if(guide.sqrMagnitude<.98f || line.sqrMagnitude<.98f){ResetPose();return;}
            Vector3 bent=a+line*x+guide*h;
            var end=a+line*d;
            var mid=Vector3.Lerp(b,bent,Mathf.Clamp01(t*3f));
            var turn=Quaternion.FromToRotation(b-a,mid-a)*shoulder.rotation;
            var forearm=Quaternion.FromToRotation(c-b,end-mid)*elbow.rotation;
            var palm=Quaternion.LookRotation(skin.MultiplyVector(restDirection),skin.MultiplyVector(Vector3.up))*handBasis;
            upperProxy.SetPositionAndRotation(a,turn);
            lowerProxy.SetPositionAndRotation(mid,forearm);
            handProxy.SetPositionAndRotation(end,Quaternion.Slerp(wrist.rotation,palm,t));
            if(!linked){garment.bones=posed;linked=true;}
        }
    }
}
#endif
