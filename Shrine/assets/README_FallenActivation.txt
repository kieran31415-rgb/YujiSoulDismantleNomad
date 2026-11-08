Fallen activation sound asset input for SHRINE v0.8.30.

Add the exact original user video under this folder named:
  Shrine/assets/FallenActivationSource.mp4

The branch's GitHub Actions build converts its first audio track with ffmpeg to:
  dist/Assets/FallenActivation.wav

The built ShrineNomad.dll plays that WAV once each time The Fallen changes from OFF to ON. It must be installed at:
  <your SHRINE mod folder>/Assets/FallenActivation.wav

Without the WAV, the code plays no audio and logs a warning. The six existing FallenMarkings textures must be preserved from v0.8.29.

Marking overlay fade-in: 0.55 seconds; fade-out: 0.40 seconds.
Do not publish the raw user's video publicly without consent.
