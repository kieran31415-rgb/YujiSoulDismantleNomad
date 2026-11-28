using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Loads ShrineCombatTest/Sounds/*.wav (PCM 16-bit mono 44.1kHz) once and
    /// plays them at a point. Reflection because the PC reference assemblies
    /// omit UnityEngine.AudioModule. A missing/bad file never breaks gameplay.
    /// </summary>
    internal static class ShrineSoundBank
    {
        private sealed class Entry { internal object clip; internal float seconds; internal bool failed; }
        private static readonly Dictionary<string,Entry> cache=new Dictionary<string,Entry>();
        private static Type clipType,sourceType;
        private static MethodInfo create,setData,playAtPoint;
        private static bool resolved;

        private static bool Resolve()
        {
            if(resolved)return clipType!=null && sourceType!=null && create!=null && setData!=null && playAtPoint!=null;
            resolved=true;
            clipType=Find("AudioClip");sourceType=Find("AudioSource");
            if(clipType==null||sourceType==null)return false;
            create=clipType.GetMethod("Create",BindingFlags.Public|BindingFlags.Static,null,
                new Type[]{typeof(string),typeof(int),typeof(int),typeof(int),typeof(bool)},null);
            setData=clipType.GetMethod("SetData",BindingFlags.Public|BindingFlags.Instance,null,
                new Type[]{typeof(float[]),typeof(int)},null);
            playAtPoint=sourceType.GetMethod("PlayClipAtPoint",BindingFlags.Public|BindingFlags.Static,null,
                new Type[]{clipType,typeof(Vector3),typeof(float)},null);
            return create!=null && setData!=null && playAtPoint!=null;
        }
        private static Type Find(string shortName)
        {
            Type t=Type.GetType("UnityEngine."+shortName+", UnityEngine.AudioModule",false);
            if(t!=null)return t;
            foreach(Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {t=asm.GetType("UnityEngine."+shortName,false);if(t!=null)return t;}
            return null;
        }
        private static string Root(string modRoot)
        {
            return String.IsNullOrEmpty(modRoot) ?
                Path.Combine(Application.persistentDataPath,"Mods","ShrineBeta") : modRoot;
        }
        private static Entry Load(string file,string modRoot)
        {
            Entry e;
            if(cache.TryGetValue(file,out e) && (e.clip!=null||e.failed))return e;
            e=new Entry();cache[file]=e;
            try
            {
                if(!Resolve())throw new MissingMemberException("Unity audio runtime");
                string path=Path.Combine(Path.Combine(Root(modRoot),"Sounds"),file);
                if(!File.Exists(path))throw new FileNotFoundException("Sound missing",path);
                byte[] b=File.ReadAllBytes(path);
                if(b.Length<44 || System.Text.Encoding.ASCII.GetString(b,0,4)!="RIFF" ||
                   System.Text.Encoding.ASCII.GetString(b,8,4)!="WAVE")
                    throw new InvalidDataException("Not RIFF WAVE");
                int fmt=0,ch=0,rate=0,bits=0,at=-1,len=0;
                for(int c=12;c+8<=b.Length;)
                {
                    string id=System.Text.Encoding.ASCII.GetString(b,c,4);
                    int n=BitConverter.ToInt32(b,c+4);int s=c+8;
                    if(n<0||s>b.Length-n)break;
                    if(id=="fmt "&&n>=16)
                    {fmt=BitConverter.ToUInt16(b,s);ch=BitConverter.ToUInt16(b,s+2);
                     rate=BitConverter.ToInt32(b,s+4);bits=BitConverter.ToUInt16(b,s+14);}
                    else if(id=="data"){at=s;len=n;break;}
                    c=s+n+(n&1);
                }
                if(fmt!=1||ch!=1||rate!=44100||bits!=16||at<0||len<2||(len&1)!=0)
                    throw new InvalidDataException("Needs 44.1kHz 16-bit mono PCM");
                float[] samples=new float[len/2];
                for(int i=0;i<samples.Length;i++)samples[i]=BitConverter.ToInt16(b,at+i*2)/32768f;
                object clip=create.Invoke(null,new object[]{"SHRINE_"+file,samples.Length,1,rate,false});
                if(!(bool)setData.Invoke(clip,new object[]{samples,0}))
                    throw new InvalidDataException("SetData rejected");
                e.clip=clip;e.seconds=samples.Length/(float)rate;
            }
            catch(Exception ex)
            {
                e.failed=true;
                Debug.LogWarning("[SHRINE] Sound "+file+" unavailable: "+ex.GetBaseException().Message);
            }
            return e;
        }
        /// <summary>Length in seconds of the WAV, or fallback if it cannot be loaded.</summary>
        internal static float Length(string file,string modRoot,float fallback)
        {
            Entry e=Load(file,modRoot);
            return e.clip!=null ? e.seconds : fallback;
        }
        /// <summary>Plays a clip flat (2D) on a source that follows the given transform (the head),
        /// so it stays at full volume when you are carried. Stopped by the returned object's destruction.</summary>
        internal static GameObject PlayAttached(string file,string modRoot,Transform follow,float volume)
        {
            try
            {
                Entry e=Load(file,modRoot);
                if(e.clip==null)return null;
                GameObject g=new GameObject("SHRINE voice "+file);
                if(follow){g.transform.SetParent(follow,false);}
                Component src=g.AddComponent(sourceType);
                sourceType.GetProperty("clip").SetValue(src,e.clip,null);
                sourceType.GetProperty("volume").SetValue(src,volume,null);
                sourceType.GetProperty("spatialBlend").SetValue(src,0f,null);
                PropertyInfo pr=sourceType.GetProperty("priority");if(pr!=null)pr.SetValue(src,0,null);
                sourceType.GetMethod("Play",Type.EmptyTypes).Invoke(src,null);
                UnityEngine.Object.Destroy(g,e.seconds+.25f);
                return g;
            }
            catch(Exception ex)
            {Debug.LogWarning("[SHRINE] Sound "+file+" attached play: "+ex.GetBaseException().Message);return null;}
        }
        internal static void Play(string file,string modRoot,Vector3 at,float volume)
        {
            try
            {
                Entry e=Load(file,modRoot);
                if(e.clip!=null)playAtPoint.Invoke(null,new object[]{e.clip,at,volume});
            }
            catch(Exception ex)
            {Debug.LogWarning("[SHRINE] Sound "+file+" play: "+ex.GetBaseException().Message);}
        }
    }
}
