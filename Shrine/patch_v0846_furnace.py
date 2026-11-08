#!/usr/bin/env python3
from pathlib import Path
root=Path("Shrine/src/src")
def change(path,old,new):
 p=root/path;s=p.read_text();n=s.count(old)
 assert n==1,(path,old[:90],n)
 p.write_text(s.replace(old,new,1))
p="Shared/ShrineFurnaceGrant.cs"
change(p,"        private static bool inventoryGranted;","        private static bool inventoryGranted;\n        private static bool liveGranted;")
change(p,"                inventoryGranted=false;\n                inWheel=false;","                inventoryGranted=false;\n                liveGranted=false;\n                inWheel=false;")
change(p,
"""                object live=Member(creature,"container");
                if(!inventoryGranted && live!=null && AddToContainer(live))
                    inventoryGranted=true;""",
"""                // Saving PlayerDefault is not the live inventory. The old
                // short circuit skipped notifying Mana's live container.
                object live=Member(creature,"container");
                if(!liveGranted && live!=null)
                    liveGranted=AddToContainer(live);
                if(liveGranted)inventoryGranted=true;""")
change(p,
"""                    inventoryGranted=false;
                    Debug.Log("[SHRINE] Furnace hidden outside Incarnation;""",
"""                    inventoryGranted=false;
                    liveGranted=false;
                    Debug.Log("[SHRINE] Furnace hidden outside Incarnation;""")
change(p,
"""                try
                {
                    if(pars.Length==2 &&
                       pars[0].ParameterType==typeof(string) &&
                       pars[1].ParameterType.IsInstanceOfType(content))
                    {""",
"""                try
                {
                    // Support live Container.AddContent(Content, optional args).
                    if(method.Name=="AddContent" && pars.Length>=1 &&
                       pars.Length<=4 &&
                       pars[0].ParameterType.IsInstanceOfType(content))
                    {
                        object[] arguments=new object[pars.Length];
                        arguments[0]=content;
                        bool compatible=true;
                        for(int j=1;j<pars.Length;j++)
                        {
                            if(pars[j].HasDefaultValue)
                                arguments[j]=pars[j].DefaultValue;
                            else if(pars[j].ParameterType==typeof(bool))
                                arguments[j]=true;
                            else if(pars[j].ParameterType==typeof(int))
                                arguments[j]=1;
                            else {compatible=false;break;}
                        }
                        if(!compatible)continue;
                        object result=method.Invoke(inventory,arguments);
                        if(result is bool && !(bool)result)continue;
                        Debug.Log("[SHRINE] Furnace LIVE container received SpellContent");
                        return true;
                    }
                    if(pars.Length==2 &&
                       pars[0].ParameterType==typeof(string) &&
                       pars[1].ParameterType.IsInstanceOfType(content))
                    {""")
# Truly verify a void AddSpell had a result in Mana's active list.
change(p,
"""                    // Mana.AddSpell returns VOID in the actual 1.3.2
                    // SDK. It is not proof that a selectable orb exists.
                    Debug.Log("[SHRINE] Furnace native Mana."+wanted+
                        " called; checking registered spell state");
                    return true;""",
"""                    bool present=ManaHasFurnace(mana);
                    Debug.Log("[SHRINE] Furnace Mana."+wanted+
                        " invoked; live list contains Furnace="+present);
                    if(add && !present)return false;
                    return true;""")
change(p,"        private static object StaticMember(Type t,string name)\n",
"""        private static bool ManaHasFurnace(object mana)
        {
            System.Collections.IEnumerable collection=Member(mana,"spells")
                as System.Collections.IEnumerable;
            if(collection==null)return false;
            foreach(object item in collection)
            {
                if(item==null)continue;
                object value=Member(item,"Value")??item;
                if((Member(value,"id") as string)=="ShrineFurnace")
                    return true;
                object data=Member(value,"data")??
                    Member(value,"spellData");
                if((Member(data,"id") as string)=="ShrineFurnace")
                    return true;
            }
            return false;
        }

        private static object StaticMember(Type t,string name)
""")
p="Shared/ShrineFurnaceWheelIcon.cs"
change(p,"        private float nextWheelScan;",
"""        private float nextWheelScan;
        private bool repairedThisOpening;""")
change(p,
"""                secondTargetOrb = null;
                return;""",
"""                secondTargetOrb = null;
                repairedThisOpening=false;
                return;""")
change(p,
"""            for (int i=0;i<wheels.Length;i++)
            {
                WheelMenuSpell wheel=wheels[i];""",
"""            bool openFound=false;
            for (int i=0;i<wheels.Length;i++)
            {
                WheelMenuSpell wheel=wheels[i];""")
change(p,
"""                if (shown is bool && !(bool)shown) continue;
                Transform found=FindFurnaceOrb(Member(wheel,"orbs"),0);""",
"""                if(shown is bool && !(bool)shown)continue;
                if(shown is bool && (bool)shown)openFound=true;
                Transform found=FindFurnaceOrb(Member(wheel,"orbs"),0);""")
change(p,
"""                }
            }
        }

        private static Transform FindFurnaceOrb""",
"""                }
            }
            if(!openFound)
            {
                repairedThisOpening=false;
                return;
            }
            if(!targetOrb && !secondTargetOrb && !repairedThisOpening)
            {
                repairedThisOpening=true;
                // Real 1.3.2 SDK: WheelMenuSpell.Hide/Show recomputes
                // native spell orbs. Only repair a wheel already OPEN.
                for(int i=0;i<wheels.Length;i++)
                {
                    WheelMenuSpell open=wheels[i];
                    if(!open || !open.isActiveAndEnabled)continue;
                    object shown=Member(open,"isShown");
                    if(!(shown is bool) || !(bool)shown)continue;
                    open.Hide();open.Show();
                }
                Debug.LogWarning("[SHRINE] Furnace had no native orb in "+
                    "open wheel; rebuilt UI after granting live spell");
            }
        }

        private static Transform FindFurnaceOrb""")
change(p,
"""            string displayed=Member(candidate,"displayName") as string;
            if (IsFurnace(id) || IsFurnace(linkedId) ||
                displayed=="Furnace" || displayed=="Furnace (Weak / Strong)")""",
"""            string displayed=Member(candidate,"displayName") as string;
            object data=Member(candidate,"spellData")??
                Member(candidate,"data")??
                Member(linked,"spellData")??
                Member(linked,"data");
            string dataId=Member(data,"id") as string;
            string objectName=Member(candidate,"name") as string;
            if(IsFurnace(id) || IsFurnace(linkedId) ||
               IsFurnace(dataId) || displayed=="Furnace" ||
               (objectName!=null && objectName.IndexOf("Furnace",
                   StringComparison.OrdinalIgnoreCase)>=0))""")
print("0.8.46 Furnace live spell and native open wheel repair applied")
