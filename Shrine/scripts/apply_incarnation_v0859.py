#!/usr/bin/env python3
"""Install audited one-time SHRINE soul transfer on the exact v0.8.58 expanded code."""
from pathlib import Path
import base64,bz2,hashlib,subprocess
root=Path("Shrine")
parts=[(root/("v0859_soul_part%d.txt"%i)).read_text().strip() for i in range(1,5)]
payload="".join(parts)
assert len(payload)==8648, ("source base64 length",len(payload))
source=bz2.decompress(base64.b64decode(payload))
assert hashlib.sha256(source).hexdigest()=="2fe79003d1ae334910f92d8cd612c112a4170240b5380b4a79deb3da9234a125"
target=root/"src/src/Shared/ShrinePermanentIncarnation.cs"
assert not target.exists()
target.write_bytes(source)
patch=bz2.decompress(base64.b64decode((root/"v0859_soul_repair.b64").read_text().strip()))
assert hashlib.sha256(patch).hexdigest()=="02f86f1aea6899c869707f1005453567d500c6673d5bc88246316ba3883aec5a"
repair=Path("/tmp/shrine-v0859-soul-repair.diff");repair.write_bytes(patch)
subprocess.run(["patch","--batch","--forward","-p1","-i",str(repair)],cwd=target.parent,check=True)
# Replace Unity JsonUtility with a bounded binary record; Quest SDK references do not include JSONSerializeModule.
soul=target.read_text()
old='characterId+".json"'
assert soul.count(old)==1
soul=soul.replace(old,'characterId+".soul"')
old='SoulRecord state=JsonUtility.FromJson<SoulRecord>(File.ReadAllText(path));'
assert soul.count(old)==1
soul=soul.replace(old,'SoulRecord state=ReadSoul(path);')
old='File.WriteAllText(tmp,JsonUtility.ToJson(data,true));'
assert soul.count(old)==1
soul=soul.replace(old,'File.WriteAllBytes(tmp,WriteSoul(data));')
method_marker='        private static SoulRecord LoadRecord(string path,string key)'
assert soul.count(method_marker)==1
soul=soul.replace(method_marker,"        // Bounded binary record avoids depending on Unity JSONSerializeModule on Quest.\n        // Each character has an independent file, committed by an atomic same-folder move.\n        private static byte[] WriteSoul(SoulRecord state)\n        {\n            using(var ms=new MemoryStream())\n            using(var writer=new BinaryWriter(ms,System.Text.Encoding.UTF8,true))\n            {\n                writer.Write(\"SHRINE_SOUL_V1\");\n                writer.Write(state.schema);\n                writer.Write(state.complete);\n                writer.Write(state.characterId??\"\");\n                WriteIdentity(writer,state.vessel);\n                WriteIdentity(writer,state.original);\n                writer.Flush();\n                if(ms.Length>65536)throw new InvalidDataException(\"Incarnation save exceeds size limit\");\n                return ms.ToArray();\n            }\n        }\n        private static void WriteIdentity(BinaryWriter writer,Identity identity)\n        {\n            writer.Write(identity!=null);\n            if(identity==null)return;\n            writer.Write(identity.ethnicity??\"\");\n            writer.Write(identity.creatureId??\"\");\n            string[] items=identity.wardrobes??new string[0];\n            if(items.Length>128)throw new InvalidDataException(\"Too many wardrobe entries\");\n            writer.Write(items.Length);\n            foreach(string item in items)writer.Write(item??\"\");\n        }\n        private static SoulRecord ReadSoul(string path)\n        {\n            byte[] bytes=File.ReadAllBytes(path);\n            if(bytes.Length>65536||bytes.Length<20)throw new InvalidDataException(\"Unexpected incarnation record size\");\n            using(var ms=new MemoryStream(bytes,false))\n            using(var reader=new BinaryReader(ms,System.Text.Encoding.UTF8,true))\n            {\n                if(reader.ReadString()!=\"SHRINE_SOUL_V1\")throw new InvalidDataException(\"Unrecognized incarnation record\");\n                SoulRecord result=new SoulRecord();\n                result.schema=reader.ReadInt32();result.complete=reader.ReadBoolean();\n                result.characterId=reader.ReadString();\n                result.vessel=ReadIdentity(reader);result.original=ReadIdentity(reader);\n                if(ms.Position!=ms.Length)throw new InvalidDataException(\"Trailing incarnation record bytes\");\n                return result;\n            }\n        }\n        private static Identity ReadIdentity(BinaryReader reader)\n        {\n            if(!reader.ReadBoolean())return null;\n            Identity value=new Identity{ethnicity=reader.ReadString(),creatureId=reader.ReadString()};\n            int count=reader.ReadInt32();\n            if(count<0||count>128)throw new InvalidDataException(\"Invalid wardrobe entry count\");\n            value.wardrobes=new string[count];\n            for(int i=0;i<count;i++)value.wardrobes[i]=reader.ReadString();\n            return value;\n        }\n"+'\n'+method_marker)
assert 'JsonUtility' not in soul
target.write_text(soul)
gate=root/"src/src/Shared/ShrineAbilityGate.cs"
s=gate.read_text()
changes=[
 ("            modRoot = modData != null ? modData.fullPath : null;",
  "            modRoot = modData != null ? modData.fullPath : null;\\n            ShrinePermanentIncarnation.StartSession();"),
 ("            if (!player) return;",
  "            if (!player) return;\\n            try { ShrinePermanentIncarnation.Tick(player); }\\n            catch (Exception e) { Debug.LogWarning(\\\"[SHRINE Soul] Runtime tick error: \\\"+e.Message); }"),
 ("        public override void ScriptUnload()\\n        {",
  "        public override void ScriptUnload()\\n        {\\n            ShrinePermanentIncarnation.StopSession();")
]
for before,after in changes:
 before=before.replace("\\n","\n").replace('\\\"','"')
 after=after.replace("\\n","\n").replace('\\\"','"')
 assert s.count(before)==1,(before,s.count(before))
 s=s.replace(before,after)
gate.write_text(s)
assert (root/"src/src/Shared/ShrineTechniqueDamage.cs").exists()
assert len(list((root/"src/src").rglob("*.cs")))==52
print("SHRINE v0.8.59 incarnation source installed, 52 C# files")
