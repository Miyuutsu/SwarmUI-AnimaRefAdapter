# Anima Ref Adapter for SwarmUI

SwarmUI extension providing native Generate-tab controls for **SnapRef (v1 / v2a / v2s / v3)** and **ArcAnima Reference Adapter (v2 / pilot)** on Anima models.

## Features

- **Automatic format detection:** Reads `.safetensors` header metadata (without loading weights) to filter incompatible LoRAs out of the dropdown and route each adapter to the right ComfyUI node.
- **Full SnapRef v3 support:** Single character (`cs` / `char`), art style transfer (`style`), character + style mixing (`mix`), native two-character mode (`two_characters`), multi-reference weights, and `fidelity` control.
- **ArcAnima v2 / pilot support:** Works with `anima_ref_adapter_v2_r64.safetensors` and `anima_ref_adapter_pilot_r32.safetensors`, including automatic two-character `ImageStitch` wiring, `ref_guidance`, APG/rescale correction, and `ref_end`.
- **In-UI backend install buttons:** Surfaces one-click install buttons in the Generate tab when either ComfyUI backend node pack is missing.

## Requirements

- **SwarmUI** with a **ComfyUI 0.29.0+** backend (required for SnapRef's Anima attention APIs).
- **Anima** base model, Qwen3-0.6B text encoder, and Qwen-Image VAE.
- At least one backend node pack installed in ComfyUI `custom_nodes/`:
  - **For SnapRef v3 / v2s / v2a (recommended):** Copy `comfyui/snapref/` from [snapref-v3](https://huggingface.co/0ppxnhximxr/snapref-v3) (or [ArcAnima/SnapRef](https://github.com/ArcAnima/SnapRef)) into `ComfyUI/custom_nodes/snapref/`.
    > **Note:** The upstream `ArcAnima/SnapRef` repository includes a training `requirements.txt`. If installing via SwarmUI's button fails during `pip`, copy `comfyui/snapref/` into `ComfyUI/custom_nodes/snapref/` manually—the inference nodes require no extra packages.
  - **For ArcAnima v2 / pilot:** Install [ArcAnima/ComfyUI-Anima-Ref-Adapter](https://github.com/ArcAnima/ComfyUI-Anima-Ref-Adapter) via the in-UI install button or `git clone` into `ComfyUI/custom_nodes/`.
- **Adapter weights** placed in your SwarmUI LoRA folder (e.g. `Models/Lora/`):
  - [`snapref_v3.safetensors`](https://huggingface.co/0ppxnhximxr/snapref-v3) (or `snapref_v3_fp8.safetensors`)
  - [`snapref_v2a.safetensors`](https://huggingface.co/0ppxnhximxr/snapref-v2a)
  - [`anima_ref_adapter_v2_r64.safetensors`](https://huggingface.co/ElectronGirl/anima-ref-adapter)

## Installation

1. Clone this repository into SwarmUI's `src/Extensions/` directory:
   ```bash
   cd SwarmUI/src/Extensions
   git clone [https://github.com/](https://github.com/)<your-username>/SwarmUI-AnimaRefAdapter.git AnimaRefAdapter
   ```
2. Restart SwarmUI (it will compile the extension automatically) and hard-refresh the browser (`Ctrl+Shift+R`).
3. Enable the **Anima Ref Adapter** group in the Generate tab.

## Quick Usage Guide (SnapRef v3)

| Workflow | Settings |
| :--- | :--- |
| **1 Character** | **Anima Ref Image** + `SnapRef Mode = cs` (or `char`), `SnapRef Two Characters = false` |
| **2 Characters** | **Anima Ref Image** + **Anima Ref Second Image** + `SnapRef Mode = cs` (or `char`), `SnapRef Two Characters = true`. Use `2girls` / `1girl, 1boy` in the prompt and leave `SnapRef Ref Caption` empty. |
| **Style Only** | **SnapRef Style Image** + `SnapRef Mode = style`. Describe both character and scene in the prompt. |
| **Character + Style (Mix)** | **Anima Ref Image** + **SnapRef Style Image** + `SnapRef Mode = mix` (setting a Style Image alongside a Character Image auto-routes to Mix). |
| **2 Characters + Style (Mix)** | **Anima Ref Image** + **Anima Ref Second Image** + **SnapRef Style Image** + `SnapRef Mode = mix`, `SnapRef Two Characters = true`. |

## Credits

- [ArcAnima / ComfyUI-Anima-Ref-Adapter](https://github.com/ArcAnima/ComfyUI-Anima-Ref-Adapter) (Apache-2.0)
- [ArcAnima / SnapRef](https://github.com/ArcAnima/SnapRef) & [SnapRef v3](https://huggingface.co/0ppxnhximxr/snapref-v3)
- [Gemini (Neon)](https://gemini.google.com) (All of the actual work)