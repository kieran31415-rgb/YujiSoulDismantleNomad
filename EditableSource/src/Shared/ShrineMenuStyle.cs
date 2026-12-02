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
    ///  2.4-4.0s  with the page black, the Malevolent Shrine forms like the domain's own: the skulls first, rising
    ///            up from the bottom of the page, then the shrine itself rising up behind them (R59: both stay inside
    ///            the page - they move through their own texture coordinates, never outside the book).
    /// After that the colour and font are held every frame (the game's UI kept turning labels white).
    /// Other mods' pages are never touched. UnityEngine.UI and TextMeshPro are not compile references, so their
    /// components are reached by reflection (RawImage, TMP_Text and TMP_FontAsset).
    /// </summary>
    internal static class ShrineMenuStyle
    {
        private static readonly Color Blood=new Color(.72f,.02f,.02f,1f);
        private static readonly Color Header=new Color(.95f,.06f,.04f,1f);
        private const string ShrineName="SHRINE_MenuShrine",SkullsName="SHRINE_MenuSkulls",CircleName="SHRINE_MenuDomain",ClipName="SHRINE_MenuDomainClip";
        private static RectTransform clipFrame,host;
        private const float Wait=1f,CircleEnd=2.4f,SkullsEnd=3.2f,ShrineStart=2.9f,ArtEnd=4.0f;

        private sealed class Label { internal Component text; internal object font; internal Color color; internal Vector4 margin; internal bool header; internal int order; internal float changedAt=-1f; }

        private static bool hooked;
        private static string root;
        private static UIModsMenu.ModMenu open;
        private static float openedAt;
        private static Texture2D background,circle,shrineTex,skullsTex;
        private static object jjkFont;private static bool fontTried;
        private static Type rawImageType,tmpType;
        private static PropertyInfo pColor,pFont,pMargin,pRawTexture,pRawColor,pRawUv,pRaycast;
        private static readonly Dictionary<Component,Label> labels=new Dictionary<Component,Label>();
        private static readonly List<Label> ordered=new List<Label>();
        private static float nextScan;
        private static bool warned;
        private static RectTransform shrineRect,skullsRect,circleRect;
        private static Component shrineRaw,skullsRaw,circleRaw;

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
        /// <summary>R51: the domain animation plays once per activation of The Fallen; switching The Fallen off
        /// re-arms it. Without The Fallen the page is not restyled (the Controls explanations still show).</summary>
        internal static void Tick(){if(!ShrineRuntime.IsActive)played=false;}
        private static bool played,styled,skip;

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
                styled=ShrineRuntime.IsActive && ShrineDismantleVisibility.FallenMenu;
                skip=styled && played;
                if(skip)openedAt=Time.unscaledTime-ArtEnd-1f;   // already seen: straight to the finished page
                if(styled)played=true;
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
            Transform oldBg=area.Find("SHRINE_MenuBackground");if(oldBg)UnityEngine.Object.Destroy(oldBg.gameObject);
            // R49: the circle lives in the page's viewport (the content's parent), behind the whole option list and
            // stretched over the visible page; it is clipped by drawing it through its own texture coordinates (no
            // mask: the R38 RectMask2D frame, then the layout, hid it). Pure black.
            Transform old=area.Find(ClipName);if(old)UnityEngine.Object.Destroy(old.gameObject);
            host=area.parent?(RectTransform)area.parent:(RectTransform)area;
            circleRect=Layer(host,CircleName,circle,true);
            shrineRect=Layer(host,ShrineName,shrineTex,true);
            skullsRect=Layer(host,SkullsName,skullsTex,true);
            IgnoreLayout(circleRect.gameObject);IgnoreLayout(shrineRect.gameObject);IgnoreLayout(skullsRect.gameObject);
            LogHierarchy(host);
            shrineRaw=shrineRect.GetComponent(rawImageType);skullsRaw=skullsRect.GetComponent(rawImageType);circleRaw=circleRect.GetComponent(rawImageType);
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
            try
            {
                // R52: The Fallen switched on with the page open starts the animation there and then.
                if(!styled && ShrineRuntime.IsActive && ShrineDismantleVisibility.FallenMenu){styled=true;skip=false;played=true;openedAt=Time.unscaledTime;}
                // R61: Visuals > Fallen Menu switched off with the page open: back to the normal page.
                if(styled && !ShrineDismantleVisibility.FallenMenu){Restore();styled=false;}
                if(!styled)
                {
                    if(Time.unscaledTime>=nextScan){nextScan=Time.unscaledTime+.5f;Scan();}
                    return;
                }
                Animate(Time.unscaledTime-openedAt);
            }
            catch(Exception e){if(!warned){warned=true;Debug.LogWarning("[SHRINE Menu] animation stopped: "+e.Message);}driver.enabled=false;}
        }

        private static void Animate(float t)
        {
            if(t<Wait)return;   // the first second is the ordinary page
            var area=(RectTransform)open.contentArea.transform;
            Rect r=area.rect;
            // R61: new words (another page, a changed value) are picked up fast and, once the domain fills the
            // page, turn red at once - they no longer show white first.
            if(Time.unscaledTime>=nextScan){nextScan=Time.unscaledTime+.12f;Scan();}

            // Behind everything: the domain (black circle over the visible page), then the shrine art, then the words.
            RectTransform page=host?host:area;
            Rect pr=page.rect;
            if(circleRect.parent!=page)circleRect.SetParent(page,false);
            circleRect.SetAsFirstSibling();
            circleRect.anchorMin=Vector2.zero;circleRect.anchorMax=Vector2.one;circleRect.offsetMin=Vector2.zero;circleRect.offsetMax=Vector2.zero;
            FillPage(shrineRect,page);FillPage(skullsRect,page);
            shrineRect.SetSiblingIndex(1);skullsRect.SetSiblingIndex(2);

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
                    l.changedAt=t>=CircleEnd?t-1f:t;
                    if(jjkFont!=null)pFont.SetValue(l.text,jjkFont,null);
                }
                else if(jjkFont!=null && !ReferenceEquals(pFont.GetValue(l.text,null),jjkFont))pFont.SetValue(l.text,jjkFont,null);
                float k=skip?1f:Mathf.Clamp01((t-l.changedAt)/.25f);
                Color target=l.header?Header:Blood;
                pColor.SetValue(l.text,Color.Lerp(l.color,target,k),null);
            }

            // 3. Once the domain fills the page it forms like the domain does: the skulls rise first, then the shrine
            // rises up behind them. Both fill the page (cropped to its shape) and move only through their texture
            // coordinates, so nothing ever shows outside the page.
            Rect cover;
            float aspect=pr.width>1f && pr.height>1f?pr.width/pr.height:1f;
            cover=aspect>=1f?new Rect(0f,(1f-1f/aspect)*.5f,1f,1f/aspect):new Rect((1f-aspect)*.5f,0f,aspect,1f);
            RiseIn(skullsRect,skullsRaw,cover,(t-CircleEnd)/(SkullsEnd-CircleEnd),.16f);
            RiseIn(shrineRect,shrineRaw,cover,(t-ShrineStart)/(ArtEnd-ShrineStart),.42f);
        }

        private static void FillPage(RectTransform art,RectTransform page)
        {
            if(art.parent!=page)art.SetParent(page,false);
            art.anchorMin=Vector2.zero;art.anchorMax=Vector2.one;art.offsetMin=Vector2.zero;art.offsetMax=Vector2.zero;
        }

        /// <summary>One art layer rising into place (a: 0..1 progress; drop: how far below it starts, in page heights).</summary>
        private static void RiseIn(RectTransform rt,Component raw,Rect cover,float a,float drop)
        {
            bool on=a>0f;
            if(rt.gameObject.activeSelf!=on)rt.gameObject.SetActive(on);
            if(!on)return;
            a=Mathf.Clamp01(a);
            float ease=1f-(1f-a)*(1f-a)*(1f-a);
            Rect uv=cover;uv.y+=(1f-ease)*drop*cover.height;   // the window higher up the picture = the picture lower down
            pRawUv.SetValue(raw,uv,null);
            float bright=Mathf.Lerp(.25f,1f,ease);
            pRawColor.SetValue(raw,new Color(bright,bright,bright,Mathf.Clamp01(a*2.5f)),null);
        }

        /// <summary>Finds every label on the page (and our name in the mod list) and remembers its own look.</summary>
        private static void Scan()
        {
            var found=new List<Component>();
            found.AddRange(open.contentArea.GetComponentsInChildren(tmpType,true));
            var toggle=typeof(UIModsMenu.ModMenu).GetField("toggle")?.GetValue(open) as Component;
            if(toggle)found.AddRange(toggle.GetComponentsInChildren(tmpType,true));
            try{PlaceExplanations(found);}catch(Exception e){if(!warned){warned=true;Debug.LogWarning("[SHRINE Menu] explanations: "+e.Message);}}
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

        // ---- Controls page explanations (R50) ------------------------------------------------------------------
        private static PropertyInfo pText;
        /// <summary>Under each Controls entry (found by its name), its explanation, as its own row in the list.</summary>
        private static void PlaceExplanations(List<Component> found)
        {
            if(pText==null)pText=tmpType.GetProperty("text");
            Type layoutGroup=Type.GetType("UnityEngine.UI.LayoutGroup, UnityEngine.UI");
            Type layoutElement=Type.GetType("UnityEngine.UI.LayoutElement, UnityEngine.UI");
            if(pText==null || layoutGroup==null || layoutElement==null)return;
            foreach(Component c in found)
            {
                if(!c)continue;
                string label=(pText.GetValue(c,null) as string)??"";
                foreach(string[] entry in ShrineControlsSettings.Entries)
                {
                    if(label.Trim()!=entry[0])continue;
                    Transform row=c.transform;
                    while(row.parent && !row.parent.GetComponent(layoutGroup))row=row.parent;
                    if(!row.parent)break;
                    HideToggleWords(row,c);
                    string name="SHRINE_Explain_"+entry[0];
                    if(row.parent.Find(name))break;
                    float height=Mathf.Clamp(entry[1].Length*.42f,60f,200f);
                    var holder=new GameObject(name,typeof(RectTransform));holder.layer=row.gameObject.layer;
                    holder.transform.SetParent(row.parent,false);
                    holder.transform.SetSiblingIndex(row.GetSiblingIndex()+1);
                    Component le=holder.AddComponent(layoutElement);
                    layoutElement.GetProperty("minHeight").SetValue(le,height,null);
                    layoutElement.GetProperty("preferredHeight").SetValue(le,height,null);
                    // A copy of the entry's own label (same font and style), wrapping the explanation.
                    var words=UnityEngine.Object.Instantiate(c.gameObject,holder.transform,false);
                    words.name="Explanation";
                    foreach(Component extra in words.GetComponents<Component>())
                        if(extra && extra.GetType().Name.Contains("Layout"))UnityEngine.Object.Destroy(extra);
                    var wr=(RectTransform)words.transform;
                    wr.anchorMin=Vector2.zero;wr.anchorMax=Vector2.one;wr.pivot=new Vector2(.5f,.5f);
                    wr.offsetMin=new Vector2(16f,4f);wr.offsetMax=new Vector2(-16f,-4f);
                    Component tmp=words.GetComponent(tmpType);
                    if(tmp)
                    {
                        pText.SetValue(tmp,entry[1],null);
                        PropertyInfo wrap=tmpType.GetProperty("enableWordWrapping");if(wrap!=null)wrap.SetValue(tmp,true,null);
                        PropertyInfo auto=tmpType.GetProperty("enableAutoSizing");if(auto!=null)auto.SetValue(tmp,true,null);
                        PropertyInfo min=tmpType.GetProperty("fontSizeMin");if(min!=null)min.SetValue(tmp,8f,null);
                    }
                    break;
                }
            }
        }

        /// <summary>R59: a Controls entry is a button only for its explanation - hide the Enable/Disable (On/Off) words and
        /// the switch they sit on, in that entry's row.</summary>
        private static void HideToggleWords(Transform row,Component label)
        {
            Type selectable=Type.GetType("UnityEngine.UI.Selectable, UnityEngine.UI");
            foreach(Component t in row.GetComponentsInChildren(tmpType,true))
            {
                if(!t || t==label)continue;
                string w=((pText.GetValue(t,null) as string)??"").Trim().ToLowerInvariant();
                if(w!="enable" && w!="disable" && w!="enabled" && w!="disabled" && w!="on" && w!="off")continue;
                Transform hide=t.transform;
                // The switch itself (the nearest button above the words, short of the row and of the entry's label).
                if(selectable!=null)
                    for(Transform p=t.transform;p && p!=row;p=p.parent)
                        if(p.GetComponent(selectable) && !label.transform.IsChildOf(p)){hide=p;break;}
                if(hide.gameObject.activeSelf)hide.gameObject.SetActive(false);
            }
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
            if(shrineRect)shrineRect.gameObject.SetActive(false);
            if(skullsRect)skullsRect.gameObject.SetActive(false);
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
            if(background && shrineTex && skullsTex)return true;
            if(String.IsNullOrEmpty(root))return false;
            string path=Path.Combine(root,"Assets","UI","menu_background.jpg");
            if(!File.Exists(path)){Debug.LogWarning("[SHRINE Menu] missing "+path);return false;}
            background=new Texture2D(2,2,TextureFormat.RGB24,true);
            if(!ImageConversion.LoadImage(background,File.ReadAllBytes(path),false)){UnityEngine.Object.Destroy(background);background=null;return false;}
            background.name="SHRINE Malevolent Shrine menu";background.wrapMode=TextureWrapMode.Clamp;background.filterMode=FilterMode.Trilinear;background.anisoLevel=4;
            // R59: the picture split in two at the skull line (about a third up), with a soft seam: the skulls in front,
            // the shrine behind them, so each can rise on its own.
            Color32[] src=background.GetPixels32();
            int W=background.width,H=background.height;
            var below=new Color32[src.Length];var above=new Color32[src.Length];
            for(int y=0;y<H;y++)
            {
                float v=(y+.5f)/H;
                float k=Mathf.Clamp01((v-.30f)/.08f);k=k*k*(3f-2f*k);   // 0 = skulls, 1 = shrine
                byte aSk=(byte)(255*(1f-k)),aSh=(byte)(255*k);
                for(int x=0;x<W;x++)
                {
                    Color32 c=src[y*W+x];
                    below[y*W+x]=new Color32(c.r,c.g,c.b,aSk);
                    above[y*W+x]=new Color32(c.r,c.g,c.b,aSh);
                }
            }
            skullsTex=new Texture2D(W,H,TextureFormat.RGBA32,true){name="SHRINE menu skulls",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,anisoLevel=4};
            skullsTex.SetPixels32(below);skullsTex.Apply(true);
            shrineTex=new Texture2D(W,H,TextureFormat.RGBA32,true){name="SHRINE menu shrine",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,anisoLevel=4};
            shrineTex.SetPixels32(above);shrineTex.Apply(true);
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
