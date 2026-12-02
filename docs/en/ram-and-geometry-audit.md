# Static Audit: Rectangle Geometry and Host Memory

## Scope and limits

This audit follows the launch, shader/pipeline, texture upload, title-memory, DirectStorage, and draw paths in the repository. It is a source-code audit, not a Windows gameplay benchmark. The byte figures below are either explicit historical measurements recorded in source comments or implementation limits; they are not promises about every machine or current game session.

The changes accompanying this note preserve texture formats, shader quality, resolution, and VRAM policy. No graphics setting is reduced to hide corruption.

## Findings: polygon stretching

The console rectangle primitive supplies three vertices. The fourth corner must be reconstructed from the vertex shader's outputs, then rasterized as two triangles. The preferred implementation is `victory_shader::emit::rect_list_gs`, inserted as a geometry shader by `victory-gpu/src/pipeline/host.rs`.

The old generator rejected a rectangle geometry stage when the pixel shader requested `SV_PrimitiveID` in a register that also contained a vertex output. This is avoidable: stage linkage is by semantic, so the generated primitive-ID output can be placed in a free output register while keeping the correct semantic and flat interpolation. The implementation now does this and returns a clear unsupported error only if all output registers are occupied.

Why the fallback is not a general fix:

- `victory-gpu/src/draw.rs` can CPU-expand some non-indexed rectangle draws when the geometry stage is absent.
- `victory-gpu/src/primitive.rs` reconstructs the fourth vertex from raw vertex inputs, not from the post-vertex-shader outputs. The source explicitly limits this shortcut to shaders linear in their inputs and supported vertex formats. Non-linear vertex transforms/interpolants can therefore differ and produce stretched or incorrect geometry.
- Indexed rectangle draws are dropped when the pipeline has no rectangle geometry stage.
- Some indirect rectangle draws without the stage are incomplete or dropped.

A host D3D12 driver can also refuse a PSO containing the geometry stage; the current code retries without it. That fallback is kept for compatibility, but it is not pixel-equivalent for every rectangle shader. Check the runtime log for `no rectangle geometry stage` and `host pipeline refused with the rectangle geometry stage` to identify which case occurred.

## Findings: RAM and memory classes

### 1. Texture staging (CPU/system RAM)

`crates/victory-gpu/src/texture.rs` keeps a host staging copy for each sampled texture so an unchanged tiled texture does not need to be detiled and uploaded again. Source telemetry documents one run ending with 2,246 live staging buffers totalling 2.1 GB. This is reusable CPU-side memory, not VRAM and not shader compilation.

The existing sweep releases unused staging entries after an idle period, taking list-held references into account. Eviction trades memory for later detiling and upload work; it does not lower texture fidelity. The launcher asks for a 1.5-second idle period, but the shared idle helper enforces a 2-second minimum.

### 2. Texture read scratch (CPU/system RAM)

The thread-local `READ` buffer is used to copy texture source memory when direct mapped reads are unsuitable. Before this change, an unset `VICTORY_READ_KEEP_MB` meant a thread retained the capacity of its largest read for the rest of the run. The default is now 32 MiB; a larger one-off buffer is released after that read. Set `VICTORY_READ_KEEP_MB` to a different integer MiB value to override it. This can cause a large texture to allocate scratch again on later reads, but it does not change texture contents or resolution.

### 3. Shader containers and translations (CPU/system RAM)

`crates/victory-gpu/src/pipeline.rs` retains original shader containers and their translated host DXIL. The original global de-duplication map held strong `Arc` references and the source comment said these objects were never released. The title can create around 60,000 pipeline objects early in a run, while only a small subset is drawn. The global index is now weak: live pipeline objects still own and reuse their shaders, but shaders with no remaining owner can be dropped. Accounting counters now follow creation, translation, and drop, including linked translated shaders.

This does not discard a shader still referenced by a live pipeline. It only removes unintended lifetime extension by the global index.

### 4. Title/XMem backing (virtual memory, commit, and resident RAM)

`crates/victory-hle/src/modules/xmem.rs` implements console virtual and physical memory. The launcher sets `VICTORY_FILE_PHYSICAL=1`, using sparse file-backed sections when available instead of charging all physical pages to the Windows pagefile commit. Source comments describe a title request around 6.1 GiB and an estimated 4.7–6 GiB reduction in Windows commit charge on certain 16-GiB hosts.

Commit charge is not the same as resident working set. Sparse file backing does not make touched pages disappear: the Windows memory manager still pages them in as the game accesses them. It can reduce commit pressure and OOM risk, not guarantee a matching reduction in physical RAM use.

### 5. GPU shadows and snapshots

`crates/victory-gpu/src/shadow.rs` mirrors title buffers for host GPU access and tracks writes so CPU/GPU data remains coherent. Some allocations are snapshots of ranges that shaders may write. These are correctness-critical; aggressive trimming or changing copy-back semantics can overwrite newer GPU data or lose geometry. The source explicitly documents a prior `VICTORY_SEND_CHANGED=1` experiment that made geometry explode. Keep that option off.

The optional kept-snapshot mode is off by default. When enabled its configured budget is limited; the separate reusable snapshot pool also has a total byte budget (128 MiB on limited-host-RAM systems, 512 MiB otherwise). Do not increase it just to reduce allocations without a measured profile.

### 6. Addressable structure memory and VRAM

`crates/victory-gpu/src/memory.rs` manages host GPU copies of console memory addressed by shaders (including structure-building paths). Its page arena has a documented 3-GiB maximum. This is a GPU-resource/address-space limit, not a statement that 3 GiB of ordinary CPU RAM is always resident. Missing pages can make shader loads return zero or stores disappear; shrinking this allocator blindly can create missing geometry or broken lighting.

### 7. DirectStorage and assets

`crates/victory-hle/src/modules/dstorage.rs` uses one shared in-flight staging budget of 32 MiB by default. It accounts for file source bytes, zlib intermediates when relevant, and page-destination bounce buffers. This is a bounded transient path, not an unbounded allocation per worker.

The game image path in `apps/victory/src/run.rs` temporarily reads and prepares the executable image. Its source comment records two 114.7-MB blocks in one observed load, then explicitly drops both after mapping. This is a launch-time peak, not a permanent per-frame cache.

Shader warm-up is a separate launcher action (`warm --all-known --jobs 6`) and is refused while the game is open. It should not be blamed for ordinary launch memory unless it was explicitly started.

## Changes in this branch

- `crates/victory-shader/src/emit/rect.rs`: place a conflicting generated `SV_PrimitiveID` in a free output register; add regression tests for relocation and the no-free-register case.
- `crates/victory-gpu/src/pipeline.rs`: weak global shader index, periodic expired-entry pruning, and live-memory counter decrement on drop; add a shader-lifetime regression test.
- `crates/victory-gpu/src/texture.rs`: default per-thread read-scratch retention cap of 32 MiB, configurable with `VICTORY_READ_KEEP_MB`.
- `docs/en/ram-and-geometry-audit.md` and `docs/ru/ram-and-geometry-audit.md`: audit and validation notes.

## Validation still required

The new unit tests are added but have not been executed in this environment. A Windows build with the repository's locked/offline dependencies, the shader tests, and an actual D3D12 run on the affected GPU are still required. Capture before/after working set, private bytes/commit, available physical RAM, DXGI local/non-local memory, texture staging bytes, shader-cache bytes, and the same scene/log markers. Report working set separately from commit and VRAM.

For polygon stretching, capture the complete log around the first affected frame and identify whether the rectangle geometry stage was generated, refused by the driver, or bypassed by a fallback. Do not lower texture quality, resolution, or geometry budgets as a substitute for that diagnosis.
