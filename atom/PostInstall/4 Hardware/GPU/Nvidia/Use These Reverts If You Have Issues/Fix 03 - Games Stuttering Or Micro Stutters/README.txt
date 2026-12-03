FIX 03 - GAMES STUTTERING OR MICRO STUTTERS
============================================
Use this if games are stuttering, have micro stutters, or screen
tearing after applying the GPU tweaks.

Some tweaks disable Variable Refresh Rate (G-Sync/FreeSync) and
GPU scheduling features that help games run smoothly.

WHAT TO RUN (in order, run numbered .reg files 1-4):
  01 - Revert Variable Refresh Rate.reg
       Re-enables G-Sync / FreeSync (fixes screen tearing)
  02 - Revert GPU Preemption.reg
       Re-enables GPU preemption (fixes micro stutters)
  03 - Revert MPO.reg
       Re-enables Multi-Plane Overlay (fixes compositor stutters)
  04 - Revert Hardware Accelerated GPU Scheduling.reg
       Re-enables HAGS (helps frame pacing)

RUN EACH FILE:
  1. Double-click each .reg file and click "Yes" when prompted.
  2. Restart your PC after running all 4 files.
  3. Also enable G-Sync in NVIDIA Control Panel if you have it.
