using System;
using System.IO;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Restyles ONLY this mod's page in BOOK &gt; Mods: the Malevolent Shrine artwork behind the options (darkened
    /// with a vignette so the text stays readable) and every label in blood red, category headers brighter.
    /// Other mods' pages are never touched. UnityEngine.UI / TextMeshPro are not compile references, so the UI
    /// components are reached by reflection (RawImage, Image, TextMeshProUGUI all expose color/texture properties).
    /// </summary>
    internal static class ShrineMenuStyle
    {
        private static readonly Color Blood=new Color(.78f,.02f,.02f,1f);
        private static readonly Color Header=new Color(1f,.10f,.06f,1f);
        private const string BackgroundName="SHRINE_MenuBackground";

        private static bool hooked;
        private static string root;
        private static Texture2D background;
        private static UIModsMenu.ModMenu open;
        private static float next;
        private static Type rawImageType,imageType;
        private static bool warned;

        internal static void Hook(string modRoot)
        {
            root=modRoot;
            if(hooked)return;
            try
            {
                UIModsMenu.OnModMenuOpened+=Opened;
                UIModsMenu.OnModMenuClosed+=Closed;
                hooked=true;
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Menu] could not hook the mods menu: "+e.Message);}
        }

        internal static void Unhook()
        {
            if(!hooked)return;
            try{UIModsMenu.OnModMenuOpened-=Opened;UIModsMenu.OnModMenuClosed-=Closed;}catch(Exception){}
            hooked=false;open=null;
        }

        private static bool Mine(UIModsMenu.ModMenu menu)
        {
            if(menu==null || menu.modData==null)return false;
            if(!String.IsNullOrEmpty(root) && !String.IsNullOrEmpty(menu.modData.fullPath))
                return Path.GetFullPath(menu.modData.fullPath).TrimEnd('/','\\')==Path.GetFullPath(root).TrimEnd('/','\\');
            return menu.modData.Name=="SHRINE Beta";
        }

        private static void Opened(UIModsMenu.ModMenu menu)
        {
            open=Mine(menu)?menu:null;
            if(open!=null){next=0f;Tick();}
        }
        private static void Closed(UIModsMenu.ModMenu menu){if(menu==open)open=null;}

        /// <summary>Re-applied a few times a second while the page is open: rows are created and recoloured on expand.</summary>
        internal static void Tick()
        {
            if(open==null || Time.unscaledTime<next)return;
            next=Time.unscaledTime+.25f;
            try{Apply(open);}
            catch(Exception e){if(!warned){warned=true;Debug.LogWarning("[SHRINE Menu] styling skipped: "+e.Message);}}
        }

        private static void Apply(UIModsMenu.ModMenu menu)
        {
            if(!menu.contentArea){open=null;return;}
            Transform area=menu.contentArea.transform;
            if(rawImageType==null)
            {
                rawImageType=Type.GetType("UnityEngine.UI.RawImage, UnityEngine.UI");
                imageType=Type.GetType("UnityEngine.UI.Image, UnityEngine.UI");
            }
            var areaRect=area as RectTransform;

            // Background artwork, behind every row.
            Transform bg=area.Find(BackgroundName);
            if(!bg && rawImageType!=null && LoadBackground())
            {
                var go=new GameObject(BackgroundName,typeof(RectTransform));
                go.layer=area.gameObject.layer;
                var rt=(RectTransform)go.transform;
                rt.SetParent(area,false);rt.SetAsFirstSibling();
                rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.offsetMin=Vector2.zero;rt.offsetMax=Vector2.zero;
                Component raw=go.AddComponent(rawImageType);
                Set(raw,"texture",background);Set(raw,"color",Color.white);Set(raw,"raycastTarget",false);
                bg=go.transform;
                Debug.Log("[SHRINE Menu] Malevolent Shrine page style applied");
            }
            if(bg)
            {
                bg.SetAsFirstSibling();
                // Cover the panel without stretching the square artwork.
                Rect r=areaRect?areaRect.rect:new Rect(0,0,1,1);
                Component raw=rawImageType!=null?bg.GetComponent(rawImageType):null;
                if(raw && r.width>1f && r.height>1f)
                {
                    float aspect=r.width/r.height;
                    Rect uv=aspect>=1f?new Rect(0f,(1f-1f/aspect)*.5f,1f,1f/aspect):new Rect((1f-aspect)*.5f,0f,aspect,1f);
                    Set(raw,"uvRect",uv);
                }
            }

            // Large opaque panels inside the page would hide the artwork: make them faint smoked glass.
            if(imageType!=null && areaRect)
            {
                Vector2 size=areaRect.rect.size;
                foreach(Component image in area.GetComponentsInChildren(imageType,true))
                {
                    var rt=image.transform as RectTransform;if(!rt || image.transform==bg)continue;
                    Vector2 s=rt.rect.size;
                    if(s.x<size.x*.6f || s.y<size.y*.35f)continue;
                    object c=Get(image,"color");
                    if(c is Color col && col.a>.2f)Set(image,"color",new Color(0f,0f,0f,.2f));
                }
            }

            // Every label blood red; category headers brighter.
            Recolour(area);
            // The mod's name in the left-hand list (UnityEngine.UI.Toggle is not a compile reference: read it by reflection).
            var toggle=typeof(UIModsMenu.ModMenu).GetField("toggle")?.GetValue(menu) as Component;
            if(toggle)Recolour(toggle.transform);
        }

        private static void Recolour(Transform t)
        {
            foreach(Component c in t.GetComponentsInChildren<Component>(true))
            {
                if(!c)continue;
                string type=c.GetType().Name;
                if(type!="TextMeshProUGUI" && type!="TextMeshPro" && type!="Text")continue;
                bool header=c.GetComponentInParent<UIExpandableList>() && c.transform.parent && c.transform.parent.GetComponent<UIExpandableList>();
                Set(c,"color",header?Header:Blood);
            }
        }

        private static bool LoadBackground()
        {
            if(background)return true;
            if(String.IsNullOrEmpty(root))return false;
            string path=Path.Combine(root,"Assets","UI","menu_background.jpg");
            if(!File.Exists(path)){if(!warned){warned=true;Debug.LogWarning("[SHRINE Menu] missing "+path);}return false;}
            background=new Texture2D(2,2,TextureFormat.RGB24,true);
            if(!ImageConversion.LoadImage(background,File.ReadAllBytes(path),false)){UnityEngine.Object.Destroy(background);background=null;return false;}
            background.name="SHRINE Malevolent Shrine menu";background.wrapMode=TextureWrapMode.Clamp;background.filterMode=FilterMode.Trilinear;
            background.anisoLevel=4;
            return true;
        }

        private static void Set(object target,string property,object value)
        {
            PropertyInfo p=target.GetType().GetProperty(property,BindingFlags.Public|BindingFlags.Instance);
            if(p!=null && p.CanWrite)p.SetValue(target,value,null);
        }
        private static object Get(object target,string property)
        {
            PropertyInfo p=target.GetType().GetProperty(property,BindingFlags.Public|BindingFlags.Instance);
            return p!=null && p.CanRead?p.GetValue(target,null):null;
        }
    }
}
