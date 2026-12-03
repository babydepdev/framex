FIX 02 - DUAL MONITORS NOT WORKING PROPERLY
============================================
Use this if you cannot arrange 2 monitors correctly, one monitor
is not detected, or you get display glitches with multiple screens.

Multi-monitor setups require extra GPU bandwidth and hardware overlay
support, which some tweaks in this folder disable.

WHAT TO RUN (in order, run numbered .reg files 1-4):
  01 - Revert Configure Nvidia GPU.reg
       Re-enables Frame Buffer Compression (critical for bandwidth)
  02 - Revert Hardware Accelerated GPU Scheduling.reg
       Re-enables HAGS (helps multi-monitor management)
  03 - Revert MPO.reg
       Re-enables Multi-Plane Overlay (ESSENTIAL for multi-monitor)
  04 - Revert GPU Preemption.reg
       Re-enables preemption for display timing across monitors

RUN EACH FILE:
  1. Double-click each .reg file and click "Yes" when prompted.
  2. Restart your PC after running all 4 files.
  3. Go to Settings > System > Display and arrange your monitors.
