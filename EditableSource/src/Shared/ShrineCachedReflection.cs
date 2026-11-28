using System;
using System.Collections.Generic;
using System.Reflection;

namespace ShrineNomad
{
    /// <summary>
    /// Shared, main-thread-only cache for reflection used while SHRINE checks
    /// spell-wheel orb metadata and native AI target fields. A missing field
    /// is cached too; reading the current field/property value is never cached.
    /// This keeps live wheel/brain state intact while avoiding repeated type
    /// hierarchy walks and GetField/GetProperty allocations every frame.
    /// </summary>
    internal static class ShrineCachedReflection
    {
        private const BindingFlags Flags=BindingFlags.Public |
            BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly Dictionary<Type,Dictionary<string,MemberInfo>> Members=
            new Dictionary<Type,Dictionary<string,MemberInfo>>();

        internal static object Get(object owner,string key)
        {
            if(owner==null || string.IsNullOrEmpty(key))return null;
            Type runtimeType=owner.GetType();
            Dictionary<string,MemberInfo> byName;
            if(!Members.TryGetValue(runtimeType,out byName))
            {
                byName=new Dictionary<string,MemberInfo>(StringComparer.Ordinal);
                Members.Add(runtimeType,byName);
            }
            MemberInfo member;
            if(!byName.TryGetValue(key,out member))
            {
                for(Type current=runtimeType;current!=null;current=current.BaseType)
                {
                    FieldInfo field=current.GetField(key,Flags);
                    if(field!=null){member=field;break;}
                    PropertyInfo property=current.GetProperty(key,Flags);
                    if(property!=null && property.GetIndexParameters().Length==0)
                    {member=property;break;}
                }
                byName.Add(key,member);
            }
            FieldInfo foundField=member as FieldInfo;
            if(foundField!=null)return foundField.GetValue(owner);
            PropertyInfo foundProperty=member as PropertyInfo;
            return foundProperty!=null?foundProperty.GetValue(owner,null):null;
        }
    }
}
