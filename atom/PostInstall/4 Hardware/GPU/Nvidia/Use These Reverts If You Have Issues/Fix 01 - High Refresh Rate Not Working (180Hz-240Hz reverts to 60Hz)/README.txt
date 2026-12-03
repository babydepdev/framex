FIX 01 - HIGH REFRESH RATE NOT WORKING
=======================================
Use this if your monitor's high refresh rate (180Hz, 240Hz, etc.)
is NOT available or reverts back to 60Hz.

This happens because some GPU tweaks disable features needed to push
enough data to your monitor at high refresh rates.

WHAT TO RUN (in order, run numbered .reg files 1-5):
  01 - Revert Configure Nvidia GPU.reg
       Re-enables Frame Buffer Compression (critical for bandwidth)
  02 - Revert Hardware Accelerated GPU Scheduling.reg
       Re-enables HAGS (helps GPU manage high frame rates)
  03 - Revert GPU Preemption.reg
       Re-enables GPU preemption for proper display timing
  04 - Revert MPO.reg
       Re-enables Multi-Plane Overlay (needed for high refresh)
  05 - Revert GPU Latency.reg
       Re-enables hardware management and preemption

RUN EACH FILE:
  1. Double-click each .reg file and click "Yes" when prompted.
  2. Restart your PC after running all 5 files.
  3. Check if your high refresh rate is now available.
     (Settings > System > Display > Advanced display)
