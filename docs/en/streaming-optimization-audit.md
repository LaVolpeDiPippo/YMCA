# Follow-up audit: shaders, textures, assets, and memory pressure

## Scope

This branch is based on `fix` and adds two conservative changes in the texture and linked mesh-shader paths. This environment could not build the project or profile a Windows/D3D12 gameplay session. The benefits below are expected effects of the code, not measured benchmark claims.

## Changes

### 1. Texture reads during title-memory remapping

The launcher sets `VICTORY_TEXTURE_NO_WAIT=1`. Previously, if the runtime was remapping title memory, a texture refresh immediately gave up the direct read and used the kernel-read/fill fallback. For a very short remap this could make the read partial or defer the texture even though the mapping would have become available almost immediately.

The refresh now allows a bounded grace period controlled by `VICTORY_TEXTURE_LOCK_WAIT_US`:
- default: 250 microseconds;
- maximum: 2,000 microseconds;
- value 0: the previous immediate behavior;
- after a few short spin attempts, the thread yields instead of continuously busy-waiting.

The read lock is held for the complete direct read, preventing the runtime from changing mappings while bytes are copied. When remapping takes longer than the configured window, the previous alternate path is used; the wait is never unbounded. Texture formats, mip levels, resolution, and quality are unchanged.

### 2. Linked mesh-shader translation cache

The `LINKED` cache in `pipeline.rs` previously held strong `Arc` references to translated mesh shaders and their paired pixel shaders. Those entries could therefore retain shader containers and translated DXIL after their pipelines had been released.

The cache is now a byte-bounded in-memory LRU:
- recently used mesh/pixel pairs stay available to avoid repeatedly linking them when a pipeline is recreated;
- the default budget is 64 MiB and can be changed with `VICTORY_LINKED_SHADER_CACHE_MB` (0 disables retention; maximum 1,024 MiB). The estimate includes allocated capacities for containers, DXIL, and the main metadata vectors;
- once over budget, least-recently-used pairs are evicted first; objects still referenced by live pipelines remain alive;
- the number of keys, including negative entries, is also capped at 8,192.

The persistent shader translation cache and the D3D12 pipeline library remain enabled, so compiled results can still be reused across launches. Recently used linked pairs are reused in memory; pairs evicted to stay within the budget may need to be linked again if requested later.

## Intentionally unchanged

- **Swap/pagefile:** the patch does not pin pages with `VirtualLock` or indiscriminately prefetch virtual memory. XMem's sparse backing file reduces commit pressure, but touched data still becomes resident when accessed. Forced prefetch can grow the working set and make paging worse when free RAM is low.
- **DirectStorage:** the shared staging budget remains bounded. Raising it without peak-memory measurements could multiply source buffers, decompression intermediates, and bounce buffers.
- **Disk texture store:** remains off by default. Its reuse key is based on smaller mip data; two different textures could share that prefix while having different larger mips. Enabling it globally risks incorrect textures.
- **VRAM residency and GPU snapshots:** are not reduced or changed; missing pages or snapshots released too early can cause missing assets, broken lighting, or corrupted geometry.
- **Graphics quality:** no resolution, mip, format, detail, shader, or geometry budget is reduced.

## Compilation and loading

The repository already has two separate persistent layers: the shader translation cache and the D3D12 pipeline library. To populate known pipelines before the game encounters them, use the launcher's offline shader warm-up while the game is closed. Do not run it alongside gameplay: it would compete for CPU, memory, and I/O. This branch does not force a full compilation on every launch. The bounded LRU also avoids repeatedly linking hot mesh/pixel pairs without creating an unbounded cache.

File-backed virtual memory is paged into RAM by the Windows memory manager when it is accessed. Without measurements of page faults, hard faults, working set, commit, disk latency, and I/O queue depth, it would be incorrect to claim a faster swap-to-RAM path or to increase speculative prefetch aggressively.

## Validation still required

1. Windows build with the repository's pinned toolchain and dependencies.
2. Run the unit tests, including the two Windows-only linked-shader lifetime tests.
3. Repeatable D3D12 session, with and without the texture grace period, checking flicker, incomplete mips, missing assets, rectangles/polygons, and device removal.
4. In the same scene, measure shader translation time, shader-cache hits/misses, PSOs created/loaded, DirectStorage times, texture refresh, working set, private bytes/commit, hard faults, local/non-local VRAM, and disk latency/queue depth.

Until these checks are run, this branch is a code proposal to test, not a build certified for daily use.
