#!/usr/bin/env python3
"""Rebuild the locally inspected exact v0.8.45r1 source on the known
v0.8.44 snapshot. Fail closed if input/source bytes have changed.
"""
import base64,bz2,hashlib,subprocess
from pathlib import Path
encoded=Path("Shrine/v0845_clean_source.bz2.base64").read_text().strip()
compressed=base64.b64decode(encoded,validate=True)
assert hashlib.sha256(compressed).hexdigest()=="a59d566f4bc271c4a70b35baa88d34908e57e7ae72c66244c61be98448adc920"
patch=bz2.decompress(compressed)
assert hashlib.sha256(patch).hexdigest()=="19aff3718e8420c74ae2306be68468f2b52fdcfedbbc992edf74eeede9288950"
path=Path("/tmp/shrine_v0845r1_exact.patch")
path.write_bytes(patch)
subprocess.run(["patch","--batch","--fuzz=0","-p1","-i",str(path)],check=True)
expected={
"Dismantle/Combat/ShrineDismantleSpell.cs":"5ad75424de43b817de5aad8ff22b9ecba94c0b2446018977a77fdbad38a1ace4",
"Dismantle/Combat/ShrineDismantleHandPose.cs":"1fc6e8be62dbe7e55a2935b09e1be3d9a18abe30953ba4c0f444690744130fe2",
"Dismantle/Combat/ShrineDismantleFlightVisual.cs":"9384cad89de54f257eb6a8223dbe54509547fd0c2fd1d4d4b7a1c2da931c2d78",
"Shared/ShrineFallenStats.cs":"dab93a2a2628ecd9f74f579b2bbc56a2bce0dada82efe7e61cf732b830283fe4",
"Shared/ShrineFallenPunchImpulse.cs":"4d5f25ea3a4ce20f4fbd9774827fbcb8be358d371eb1e236e6f0431fba53bba0",
"Shared/ShrineFurnaceGrant.cs":"96fb7b7164e6aec91586598ab387682c254fd29751a659cb8994a610476d1d07"
}
for relative,want in expected.items():
    data=(Path("Shrine/src/src")/relative).read_bytes()
    actual=hashlib.sha256(data).hexdigest()
    if actual!=want:raise RuntimeError("Cleaned source mismatches "+relative+" "+actual)
print("VERIFIED all six exact cleaned v0.8.45 source files before compiling")
