using System;
using System.IO;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Two independent user-supplied audio samples: a one-shot Fuga cue at
    /// press time and cleaned crackling (no distant cries) looping only while
    /// Furnace is burning. Reflection avoids missing PC SDK AudioModule.
    /// </summary>
    internal sealed class ShrineFurnaceAudio : MonoBehaviour
    {
        private Type clipType,sourceType;
        private object voiceClip, crackleClip;
        private Component crackleSource;
        private MethodInfo sourcePlay,sourceStop,playAtPoint;
        private bool playing;
        private bool warned;
        internal void Initialize(string folder)
        {
            try
            {
                if(String.IsNullOrEmpty(folder))
                    folder=Path.Combine(Application.persistentDataPath,
                        "Mods","ShrineBeta");
                clipType=FindType("AudioClip");
                sourceType=FindType("AudioSource");
                if(clipType==null||sourceType==null)
                    throw new MissingMemberException("Quest audio module classes");
                voiceClip=ReadClip(Path.Combine(folder,"Sounds","furnace-fuga.wav"),
                    "SHRINE_Fuga_Cue");
                crackleClip=ReadClip(Path.Combine(folder,"Sounds","furnace-crackle.wav"),
                    "SHRINE_Clean_Fire_Crackle");
                playAtPoint=sourceType.GetMethod("PlayClipAtPoint",
                    BindingFlags.Public|BindingFlags.Static,null,
                    new Type[]{clipType,typeof(Vector3),typeof(float)},null);
                if(crackleClip!=null)
                {
                    crackleSource=gameObject.AddComponent(sourceType);
                    Set(sourceType,crackleSource,"clip",crackleClip);
                    Set(sourceType,crackleSource,"loop",true);
                    Set(sourceType,crackleSource,"volume",.68f);
                    Set(sourceType,crackleSource,"spatialBlend",0f);
                    Set(sourceType,crackleSource,"playOnAwake",false);
                    sourcePlay=sourceType.GetMethod("Play",Type.EmptyTypes);
                    sourceStop=sourceType.GetMethod("Stop",Type.EmptyTypes);
                }
            }
            catch(Exception e)
            {Debug.LogWarning("[SHRINE] Furnace audio initialization: "+e.Message);}
        }
        private static Type FindType(string shortName)
        {
            Type type=Type.GetType("UnityEngine."+shortName+
                ", UnityEngine.AudioModule",false);
            if(type!=null)return type;
            foreach(Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                type=asm.GetType("UnityEngine."+shortName,false);
                if(type!=null)return type;
            }
            return null;
        }
        private static void Set(Type type,object instance,
            string property,object value)
        {
            PropertyInfo p=type.GetProperty(property);
            if(p!=null && p.CanWrite)p.SetValue(instance,value,null);
        }
        private object ReadClip(string path,string name)
        {
            if(!File.Exists(path))
            {
                Debug.LogWarning("[SHRINE] Furnace optional audio missing: "+path);
                return null;
            }
            byte[] bytes=File.ReadAllBytes(path);
            if(bytes.Length<44 ||
               System.Text.Encoding.ASCII.GetString(bytes,0,4)!="RIFF" ||
               System.Text.Encoding.ASCII.GetString(bytes,8,4)!="WAVE")
                throw new InvalidDataException("Furnace audio must be PCM RIFF WAVE");
            int format=0,rate=0,channels=0,bits=0;
            int startAt=-1,amount=0;
            for(int at=12;at+8<=bytes.Length;)
            {
                string id=System.Text.Encoding.ASCII.GetString(bytes,at,4);
                int len=BitConverter.ToInt32(bytes,at+4);
                int offset=at+8;
                if(len<0 || offset>bytes.Length-len)break;
                if(id=="fmt " && len>=16)
                {
                    format=BitConverter.ToUInt16(bytes,offset);
                    channels=BitConverter.ToUInt16(bytes,offset+2);
                    rate=BitConverter.ToInt32(bytes,offset+4);
                    bits=BitConverter.ToUInt16(bytes,offset+14);
                }
                if(id=="data"){startAt=offset;amount=len;break;}
                at=offset+len+(len&1);
            }
            if(format!=1||channels!=1||rate!=44100||bits!=16||
               startAt<0 || amount<2 || (amount&1)!=0)
                throw new InvalidDataException("Furnace PCM requires 44.1kHz 16-bit mono");
            float[] samples=new float[amount/2];
            for(int i=0;i<samples.Length;i++)
                samples[i]=BitConverter.ToInt16(bytes,startAt+i*2)/32768f;
            MethodInfo create=clipType.GetMethod("Create",
                BindingFlags.Public|BindingFlags.Static,null,
                new Type[]{typeof(string),typeof(int),typeof(int),
                    typeof(int),typeof(bool)},null);
            MethodInfo setData=clipType.GetMethod("SetData",
                BindingFlags.Public|BindingFlags.Instance,null,
                new Type[]{typeof(float[]),typeof(int)},null);
            if(create==null||setData==null)
                throw new MissingMemberException("Unity AudioClip.Create/SetData");
            object clip=create.Invoke(null,new object[]{
                name,samples.Length,1,rate,false});
            bool ok=(bool)setData.Invoke(clip,new object[]{samples,0});
            if(!ok)throw new InvalidDataException("Unity rejected Furnace PCM");
            Debug.Log("[SHRINE] Furnace loaded clean audio: "+name);
            return clip;
        }

        internal void Fuga(Vector3 at)
        {
            try
            {
                if(!ShrineVoiceSettings.Fuga)return;
                if(voiceClip!=null && playAtPoint!=null)
                    playAtPoint.Invoke(null,new object[]{voiceClip,at,1f});
            }
            catch(Exception e)
            {Debug.LogWarning("[SHRINE] Furnace Fuga cue: "+e.Message);}
        }
        internal void BeginCrackle()
        {
            if(playing || crackleSource==null || sourcePlay==null)return;
            try
            {
                sourcePlay.Invoke(crackleSource,null);
                playing=true;
            }
            catch(Exception e)
            {Debug.LogWarning("[SHRINE] Furnace fire crackle: "+e.Message);}
        }
        internal void StopCrackle()
        {
            if(!playing)return;
            playing=false;
            try
            {
                if(crackleSource!=null && sourceStop!=null)
                    sourceStop.Invoke(crackleSource,null);
            }
            catch(Exception e)
            {
                if(!warned)
                {warned=true;Debug.LogWarning("[SHRINE] Furnace audio stop: "+e.Message);}
            }
        }
        private void OnDestroy()
        {
            StopCrackle();
            if(voiceClip is UnityEngine.Object)
                Destroy((UnityEngine.Object)voiceClip);
            if(crackleClip is UnityEngine.Object)
                Destroy((UnityEngine.Object)crackleClip);
        }
    }
}
