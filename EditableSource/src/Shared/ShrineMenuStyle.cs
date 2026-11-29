using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Restyles ONLY this mod's page in BOOK &gt; Mods, as a domain expanding and the shrine appearing:
    ///  0.0-1.0s  the page opens exactly as normal;
    ///  1.0-2.4s  a black circle (behind the words, clipped to this page) grows from the middle to its corners;
    ///            each label turns blood red, in the Jujutsu Kaisen font, as the circle's edge passes it;
    ///  2.4-3.5s  with the page black, the Malevolent Shrine artwork rises out of it.
    /// After that the colour and font are held every frame (the game's UI kept turning labels white).
    /// Other mods' pages are never touched. UnityEngine.UI and TextMeshPro are not compile references, so their
    /// components are reached by reflection (RawImage, TMP_Text and TMP_FontAsset).
    /// </summary>
    internal static class ShrineMenuStyle
    {
        private static readonly Color Blood=new Color(.72f,.02f,.02f,1f);
        private static readonly Color Header=new Color(.95f,.06f,.04f,1f);
        private const string BackgroundName="SHRINE_MenuBackground",CircleName="SHRINE_MenuDomain",ClipName="SHRINE_MenuDomainClip";
        private static RectTransform clipFrame,host;
        private const float Wait=1f,CircleEnd=2.4f,ArtEnd=3.5f;

        private sealed class Label { internal Component text; internal object font; internal Color color; internal Vector4 margin; internal bool header; internal int order; internal float changedAt=-1f; }

        private static bool hooked;
        private static string root;
        private static UIModsMenu.ModMenu open;
        private static float openedAt;
        private static Texture2D background,circle;
        private static object jjkFont;private static bool fontTried;
        private static Type rawImageType,tmpType;
        private static PropertyInfo pColor,pFont,pMargin,pRawTexture,pRawColor,pRawUv,pRaycast;
        private static readonly Dictionary<Component,Label> labels=new Dictionary<Component,Label>();
        private static readonly List<Label> ordered=new List<Label>();
        private static float nextScan;
        private static bool warned;
        private static RectTransform bgRect,circleRect;
        private static Component bgRaw,circleRaw;

        internal static void Hook(string modRoot)
        {
            root=modRoot;
            if(hooked)return;
            try{UIModsMenu.OnModMenuOpened+=Opened;UIModsMenu.OnModMenuClosed+=Closed;hooked=true;}
            catch(Exception e){Debug.LogWarning("[SHRINE Menu] could not hook the mods menu: "+e.Message);}
        }

        internal static void Unhook()
        {
            if(!hooked)return;
            try{UIModsMenu.OnModMenuOpened-=Opened;UIModsMenu.OnModMenuClosed-=Closed;}catch(Exception){}
            hooked=false;Restore();open=null;
        }

        /// <summary>Kept for the gate's per-frame call; the animation runs from a driver on the page itself.</summary>
        internal static void Tick(){}

        private static bool Mine(UIModsMenu.ModMenu menu)
        {
            if(menu==null || menu.modData==null)return false;
            if(!String.IsNullOrEmpty(root) && !String.IsNullOrEmpty(menu.modData.fullPath))
                return Path.GetFullPath(menu.modData.fullPath).TrimEnd('/','\\')==Path.GetFullPath(root).TrimEnd('/','\\');
            return menu.modData.Name=="SHRINE Beta";
        }

        private static void Opened(UIModsMenu.ModMenu menu)
        {
            if(!Mine(menu)){if(open!=null)Restore();open=null;return;}
            try
            {
                if(open!=null)Restore();
                open=menu;openedAt=Time.unscaledTime;
                if(!Setup(menu)){open=null;return;}
                nextScan=0f;
                var area=menu.contentArea.gameObject;
                var driver=area.GetComponent<ShrineMenuDriver>();
                if(!driver)driver=area.AddComponent<ShrineMenuDriver>();
                driver.enabled=true;
            }
            catch(Exception e){open=null;if(!warned){warned=true;Debug.LogWarning("[SHRINE Menu] styling skipped: "+e);}}
        }
        private static void Closed(UIModsMenu.ModMenu menu){if(menu==open){Restore();open=null;}}

        private static bool Setup(UIModsMenu.ModMenu menu)
        {
            if(rawImageType==null)
            {
                rawImageType=Type.GetType("UnityEngine.UI.RawImage, UnityEngine.UI");
                tmpType=Type.GetType("TMPro.TMP_Text, Unity.TextMeshPro");
                if(rawImageType==null || tmpType==null){Debug.LogWarning("[SHRINE Menu] UI types not found");return false;}
                pRawTexture=rawImageType.GetProperty("texture");pRawColor=rawImageType.GetProperty("color");
                pRawUv=rawImageType.GetProperty("uvRect");pRaycast=rawImageType.GetProperty("raycastTarget");
                pColor=tmpType.GetProperty("color");pFont=tmpType.GetProperty("font");pMargin=tmpType.GetProperty("margin");
            }
            if(!LoadArt())return false;
            Transform area=menu.contentArea.transform;
            bgRect=Layer(area,BackgroundName,background,true);
            // R49: the circle lives in the page's viewport (the content's parent), behind the whole option list and
            // stretched over the visible page; it is clipped by drawing it through its own texture coordinates (no
            // mask: the R38 RectMask2D frame, then the layout, hid it). Pure black.
            Transform old=area.Find(ClipName);if(old)UnityEngine.Object.Destroy(old.gameObject);
            host=area.parent?(RectTransform)area.parent:(RectTransform)area;
            circleRect=Layer(host,CircleName,circle,true);
            IgnoreLayout(circleRect.gameObject);IgnoreLayout(bgRect.gameObject);
            LogHierarchy(host);
            bgRaw=bgRect.GetComponent(rawImageType);circleRaw=circleRect.GetComponent(rawImageType);
            LoadFont(area);
            return true;
        }

        /// <summary>R46: the page is a layout list; without this the clip frame was laid out as a zero-height row,
        /// so the circle inside it was clipped away entirely (only the labels changed).</summary>
        private static void IgnoreLayout(GameObject go)
        {
            try
            {
                Type le=Type.GetType("UnityEngine.UI.LayoutElement, UnityEngine.UI");
                if(le==null)return;
                Component c=go.GetComponent(le);
                if(!c)c=go.AddComponent(le);
                le.GetProperty("ignoreLayout").SetValue(c,true,null);
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Menu] layout: "+e.Message);}
        }

        private static RectTransform Layer(Transform area,string name,Texture tex,bool behind)
        {
            Transform t=area.Find(name);
            if(!t)
            {
                var go=new GameObject(name,typeof(RectTransform));go.layer=area.gameObject.layer;
                t=go.transform;t.SetParent(area,false);
                Component raw=go.AddComponent(rawImageType);
                pRawTexture.SetValue(raw,tex,null);pRaycast.SetValue(raw,false,null);
            }
            var rt=(RectTransform)t;
            if(behind){rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.offsetMin=Vector2.zero;rt.offsetMax=Vector2.zero;rt.SetAsFirstSibling();}
            else{rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);rt.sizeDelta=Vector2.zero;rt.SetAsLastSibling();}
            t.gameObject.SetActive(false);
            return rt;
        }

        /// <summary>Runs every frame while the page is shown (driver on the page).</summary>
        internal static void Frame(ShrineMenuDriver driver)
        {
            if(open==null || !open.contentArea || driver.gameObject!=open.contentArea.gameObject){driver.enabled=false;return;}
            try{Animate(Time.unscaledTime-openedAt);}
            catch(Exception e){if(!warned){warned=true;Debug.LogWarning("[SHRINE Menu] animation stopped: "+e.Message);}driver.enabled=false;}
        }

        private static void Animate(float t)
        {
            if(t<Wait)return;   // the first second is the ordinary page
            var area=(RectTransform)open.contentArea.transform;
            Rect r=area.rect;
            if(Time.unscaledTime>=nextScan){nextScan=Time.unscaledTime+.5f;Scan();}

            // Behind everything: the domain (black circle over the visible page), then the shrine art, then the words.
            RectTransform page=host?host:area;
            Rect pr=page.rect;
            if(circleRect.parent!=page)circleRect.SetParent(page,false);
            circleRect.SetAsFirstSibling();
            circleRect.anchorMin=Vector2.zero;circleRect.anchorMax=Vector2.one;circleRect.offsetMin=Vector2.zero;circleRect.offsetMax=Vector2.zero;
            if(bgRect && bgRect.parent==area)bgRect.SetAsFirstSibling();

            // 1. The domain expands from the middle of the page to its corners.
            float full=Mathf.Sqrt(pr.width*pr.width+pr.height*pr.height)*.5f+4f;
            float grow=Mathf.Clamp01((t-Wait)/(CircleEnd-Wait));
            float radius=full*(grow*grow*(3f-2f*grow));
            if(!circleRect.gameObject.activeSelf)circleRect.gameObject.SetActive(true);
            float R=Mathf.Max(1f,radius);
            pRawUv.SetValue(circleRaw,new Rect(.5f-pr.width/(4f*R),.5f-pr.height/(4f*R),pr.width/(2f*R),pr.height/(2f*R)),null);
            pRawColor.SetValue(circleRaw,new Color(0f,0f,0f,1f),null);

            // 2. Each label turns blood red, in the Jujutsu Kaisen font, as the circle's edge passes it.
            Vector2 centre=pr.center;
            foreach(Label l in ordered)
            {
                if(!l.text)continue;
                if(l.changedAt<0f)
                {
                    Vector2 at=(Vector2)page.InverseTransformPoint(l.text.transform.position)-centre;
                    if(at.magnitude>radius)continue;
                    l.changedAt=t;
                    if(jjkFont!=null)pFont.SetValue(l.text,jjkFont,null);
                }
                else if(jjkFont!=null && !ReferenceEquals(pFont.GetValue(l.text,null),jjkFont))pFont.SetValue(l.text,jjkFont,null);
                float k=Mathf.Clamp01((t-l.changedAt)/.25f);
                Color target=l.header?Header:Blood;
                pColor.SetValue(l.text,Color.Lerp(l.color,target,k),null);
            }

            // 3. Once the domain fills the page, the shrine rises out of it.
            bool artOn=t>=CircleEnd;
            if(bgRect.gameObject.activeSelf!=artOn)bgRect.gameObject.SetActive(artOn);
            if(artOn)
            {
                float a=Mathf.Clamp01((t-CircleEnd)/(ArtEnd-CircleEnd));float ease=1f-(1f-a)*(1f-a)*(1f-a);
                float drop=(1f-ease)*r.height*.16f;
                bgRect.offsetMin=new Vector2(0f,-drop);bgRect.offsetMax=new Vector2(0f,-drop);
                float bright=Mathf.Lerp(.2f,1f,ease);
                pRawColor.SetValue(bgRaw,new Color(bright,bright,bright,ease),null);
                if(r.width>1f && r.height>1f)
                {
                    float aspect=r.width/r.height;
                    pRawUv.SetValue(bgRaw,aspect>=1f?new Rect(0f,(1f-1f/aspect)*.5f,1f,1f/aspect):new Rect((1f-aspect)*.5f,0f,aspect,1f),null);
                }
            }
        }

        /// <summary>Finds every label on the page (and our name in the mod list) and remembers its own look.</summary>
        private static void Scan()
        {
            var found=new List<Component>();
            found.AddRange(open.contentArea.GetComponentsInChildren(tmpType,true));
            var toggle=typeof(UIModsMenu.ModMenu).GetField("toggle")?.GetValue(open) as Component;
            if(toggle)found.AddRange(toggle.GetComponentsInChildren(tmpType,true));
            try{PlaceClips(found);}catch(Exception e){if(!warned){warned=true;Debug.LogWarning("[SHRINE Menu] clips: "+e.Message);}}
            bool added=false;
            foreach(Component c in found)
            {
                if(!c || labels.ContainsKey(c))continue;
                var l=new Label{text=c,font=pFont.GetValue(c,null),color=(Color)pColor.GetValue(c,null),margin=(Vector4)pMargin.GetValue(c,null)};
                Transform p=c.transform.parent;
                l.header=p && (p.GetComponent<UIExpandableList>() || (p.parent && p.parent.GetComponent<UIExpandableList>()));
                labels[c]=l;added=true;
            }
            if(added)
            {
                ordered.Clear();
                foreach(Label l in labels.Values)if(l.text)ordered.Add(l);
                ordered.Sort((a,b)=>b.text.transform.position.y.CompareTo(a.text.transform.position.y));
                for(int i=0;i<ordered.Count;i++)ordered[i].order=i;
            }
        }

        // ---- Controls page clips (R49) ------------------------------------------------------------------------
        private static readonly Dictionary<string,Texture2D> clips=new Dictionary<string,Texture2D>();
        private static PropertyInfo pText;
        /// <summary>Under each Controls entry (found by its name), the clip for it, as its own row in the list.</summary>
        private static void PlaceClips(List<Component> found)
        {
            if(pText==null)pText=tmpType.GetProperty("text");
            Type layoutGroup=Type.GetType("UnityEngine.UI.LayoutGroup, UnityEngine.UI");
            Type layoutElement=Type.GetType("UnityEngine.UI.LayoutElement, UnityEngine.UI");
            if(pText==null || layoutGroup==null || layoutElement==null)return;
            foreach(Component c in found)
            {
                if(!c)continue;
                string label=(pText.GetValue(c,null) as string)??"";
                foreach(string[] clip in ShrineControlsSettings.Clips)
                {
                    if(label.Trim()!=clip[0])continue;
                    // The list row holding this label: the ancestor whose parent lays the rows out.
                    Transform row=c.transform;
                    while(row.parent && !row.parent.GetComponent(layoutGroup))row=row.parent;
                    if(!row.parent)break;
                    string key=clip[2],explanation=clip[1];
                    string name="SHRINE_Clip_"+key;
                    if(row.parent.Find(name))break;
                    Texture2D tex=Clip(key);
                    if(!tex)break;
                    var holder=new GameObject(name,typeof(RectTransform));holder.layer=row.gameObject.layer;
                    holder.transform.SetParent(row.parent,false);
                    holder.transform.SetSiblingIndex(row.GetSiblingIndex()+1);
                    Component le=holder.AddComponent(layoutElement);
                    float textHeight=string.IsNullOrEmpty(explanation)?0f:120f;
                    layoutElement.GetProperty("minHeight").SetValue(le,310f+textHeight,null);
                    layoutElement.GetProperty("preferredHeight").SetValue(le,310f+textHeight,null);
                    if(textHeight>0f)
                    {
                        // The explanation, above the clip: a copy of the entry's own label (same font and style).
                        var words=UnityEngine.Object.Instantiate(c.gameObject,holder.transform,false);
                        words.name="Explanation";
                        foreach(Component extra in words.GetComponents<Component>())
                            if(extra && extra.GetType().Name.Contains("Layout"))UnityEngine.Object.Destroy(extra);
                        var wr=(RectTransform)words.transform;
                        wr.anchorMin=new Vector2(0f,1f);wr.anchorMax=new Vector2(1f,1f);wr.pivot=new Vector2(.5f,1f);
                        wr.sizeDelta=new Vector2(-24f,textHeight);wr.anchoredPosition=Vector2.zero;
                        Component tmp=words.GetComponent(tmpType);
                        if(tmp)
                        {
                            pText.SetValue(tmp,explanation,null);
                            PropertyInfo wrap=tmpType.GetProperty("enableWordWrapping");if(wrap!=null)wrap.SetValue(tmp,true,null);
                            PropertyInfo auto=tmpType.GetProperty("enableAutoSizing");if(auto!=null)auto.SetValue(tmp,true,null);
                            PropertyInfo min=tmpType.GetProperty("fontSizeMin");if(min!=null)min.SetValue(tmp,8f,null);
                        }
                    }
                    var pic=new GameObject("Clip",typeof(RectTransform));pic.layer=row.gameObject.layer;
                    pic.transform.SetParent(holder.transform,false);
                    var rt=(RectTransform)pic.transform;rt.anchorMin=rt.anchorMax=new Vector2(.5f,0f);rt.pivot=new Vector2(.5f,0f);
                    rt.sizeDelta=new Vector2(171f,304f);rt.anchoredPosition=new Vector2(0f,3f);
                    Component raw=pic.AddComponent(rawImageType);
                    pRawTexture.SetValue(raw,tex,null);pRaycast.SetValue(raw,false,null);
                    Debug.Log("[SHRINE Menu] clip placed under "+clip[0]);
                    break;
                }
            }
        }
        private static Texture2D Clip(string key)
        {
            Texture2D t;
            if(clips.TryGetValue(key,out t))return t;
            t=null;
            try
            {
                string path=Path.Combine(root,"Assets","UI","Controls",key+".png");
                if(File.Exists(path))
                {
                    t=new Texture2D(2,2,TextureFormat.RGB24,false){name="SHRINE control "+key,wrapMode=TextureWrapMode.Clamp};
                    if(!ImageConversion.LoadImage(t,File.ReadAllBytes(path),false)){UnityEngine.Object.Destroy(t);t=null;}
                }
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Menu] clip "+key+": "+e.Message);}
            clips[key]=t;
            return t;
        }

        private static bool loggedTree;
        /// <summary>Once: the page's structure in the log (for menu problems on a given game version).</summary>
        private static void LogHierarchy(Transform t)
        {
            if(loggedTree || !t)return;
            loggedTree=true;
            try
            {
                var sb=new System.Text.StringBuilder("[SHRINE Menu] page: ");
                Dump(t,0,sb);
                Debug.Log(sb.ToString());
            }
            catch(Exception){}
        }
        private static void Dump(Transform t,int depth,System.Text.StringBuilder sb)
        {
            if(depth>2)return;
            sb.Append(" | ").Append(new string('>',depth)).Append(t.name).Append('[');
            foreach(Component c in t.GetComponents<Component>())if(c)sb.Append(c.GetType().Name).Append(',');
            sb.Append(']');
            int n=Mathf.Min(t.childCount,6);
            for(int i=0;i<n;i++)Dump(t.GetChild(i),depth+1,sb);
        }

        /// <summary>Puts every label back exactly as the game drew it and hides our layers.</summary>
        private static void Restore()
        {
            foreach(Label l in labels.Values)
            {
                if(!l.text)continue;
                try{pFont.SetValue(l.text,l.font,null);pColor.SetValue(l.text,l.color,null);pMargin.SetValue(l.text,l.margin,null);}catch(Exception){}
            }
            labels.Clear();ordered.Clear();
            if(bgRect)bgRect.gameObject.SetActive(false);
            if(circleRect)circleRect.gameObject.SetActive(false);
            if(clipFrame)clipFrame.gameObject.SetActive(false);
        }

        private static bool LoadArt()
        {
            if(!circle)
            {
                const int N=256;circle=new Texture2D(N,N,TextureFormat.RGBA32,false){name="SHRINE domain circle",wrapMode=TextureWrapMode.Clamp};
                var px=new Color32[N*N];
                for(int y=0;y<N;y++)for(int x=0;x<N;x++)
                {
                    float d=Mathf.Sqrt((x-N/2f+.5f)*(x-N/2f+.5f)+(y-N/2f+.5f)*(y-N/2f+.5f))/(N/2f);
                    px[y*N+x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01((1f-d)/.04f)));
                }
                circle.SetPixels32(px);circle.Apply();
            }
            if(background)return true;
            if(String.IsNullOrEmpty(root))return false;
            string path=Path.Combine(root,"Assets","UI","menu_background.jpg");
            if(!File.Exists(path)){Debug.LogWarning("[SHRINE Menu] missing "+path);return false;}
            background=new Texture2D(2,2,TextureFormat.RGB24,true);
            if(!ImageConversion.LoadImage(background,File.ReadAllBytes(path),false)){UnityEngine.Object.Destroy(background);background=null;return false;}
            background.name="SHRINE Malevolent Shrine menu";background.wrapMode=TextureWrapMode.Clamp;background.filterMode=FilterMode.Trilinear;background.anisoLevel=4;
            return true;
        }

        /// <summary>A dynamic TextMeshPro font from Assets/UI/JujutsuKaisen.ttf (TMP 3.2 reads a font file directly).</summary>
        private static void LoadFont(Transform area)
        {
            if(fontTried)return;
            fontTried=true;
            try
            {
                string path=Path.Combine(root,"Assets","UI","JujutsuKaisen.ttf");
                if(!File.Exists(path)){Debug.LogWarning("[SHRINE Menu] missing font "+path);return;}
                Type assetType=Type.GetType("TMPro.TMP_FontAsset, Unity.TextMeshPro");
                MethodInfo create=null;
                foreach(MethodInfo m in assetType.GetMethods(BindingFlags.Public|BindingFlags.Static))
                {
                    if(m.Name!="CreateFontAsset")continue;
                    ParameterInfo[] p=m.GetParameters();
                    if(p.Length==7 && p[0].ParameterType==typeof(string) && p[1].ParameterType==typeof(int)){create=m;break;}
                }
                if(create==null){Debug.LogWarning("[SHRINE Menu] this TextMeshPro cannot load a font file; keeping the game font");return;}
                object sdf=Enum.Parse(create.GetParameters()[4].ParameterType,"SDFAA");
                jjkFont=create.Invoke(null,new object[]{path,0,90,9,sdf,1024,1024});
                if(jjkFont==null){Debug.LogWarning("[SHRINE Menu] font file could not be read");return;}
                ((UnityEngine.Object)jjkFont).name="SHRINE Jujutsu Kaisen";
                // Anything the font lacks falls back to the game's own font.
                Component sample=area.GetComponentInChildren(tmpType,true);
                object gameFont=sample?pFont.GetValue(sample,null):null;
                PropertyInfo fb=assetType.GetProperty("fallbackFontAssetTable");
                if(gameFont!=null && fb!=null)
                {
                    var list=(System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(assetType));
                    list.Add(gameFont);fb.SetValue(jjkFont,list,null);
                }
                Debug.Log("[SHRINE Menu] Jujutsu Kaisen font loaded");
            }
            catch(Exception e){jjkFont=null;Debug.LogWarning("[SHRINE Menu] font load failed: "+e.GetBaseException().Message);}
        }
    }

    internal sealed class ShrineMenuDriver : MonoBehaviour
    {
        private void LateUpdate(){ ShrineMenuStyle.Frame(this); }
    }
}
