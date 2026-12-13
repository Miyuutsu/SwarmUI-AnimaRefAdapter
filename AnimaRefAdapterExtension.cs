using Newtonsoft.Json.Linq;
using SwarmUI.Builtin_ComfyUIBackend;
using SwarmUI.Core;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using SwarmUI.Text2Image;
using SwarmUI.Utils;

namespace AnimaRefAdapter;

public class AnimaRefAdapterExtension : Extension
{
    public static T2IParamGroup AnimaRefGroup;

    public static T2IRegisteredParam<Image> RefImage;
    public static T2IRegisteredParam<Image> RefImage2;
    public static T2IRegisteredParam<string> AdapterLora;
    public static T2IRegisteredParam<double> RefMegapixels;

    // Shared / v2 guidance controls (also used by SnapRef when snapref_guidance is enabled)
    public static T2IRegisteredParam<double> RefGuidance;
    public static T2IRegisteredParam<string> Correction;
    public static T2IRegisteredParam<double> RefEnd;

    // ArcAnima v2 / pilot only
    public static T2IRegisteredParam<double> V2Strength;

    // SnapRef only
    public static T2IRegisteredParam<Image> SnapRefStyleImage;
    public static T2IRegisteredParam<Image> SnapRefStyleImage2;
    public static T2IRegisteredParam<string> SnapRefMode;
    public static T2IRegisteredParam<bool> SnapRefTwoCharacters;
    public static T2IRegisteredParam<double> SnapRefWeight;
    public static T2IRegisteredParam<double> SnapRefWeight2;
    public static T2IRegisteredParam<double> SnapRefStyleWeight;
    public static T2IRegisteredParam<string> SnapRefMixCharMode;
    public static T2IRegisteredParam<double> SnapRefFidelity;
    public static T2IRegisteredParam<string> SnapRefCaption;
    public static T2IRegisteredParam<bool> SnapRefGuidance;

    private enum AdapterFormat { None, Legacy, SnapRef }

    private static readonly string[] DefaultHfAdapters =
    [
        "anima_ref_adapter_v2_r64.safetensors",
        "anima_ref_adapter_pilot_r32.safetensors"
    ];
    private static readonly ConcurrentDictionary<string, (long Mtime, AdapterFormat Format)> MetadataCache = new();

    public override void OnPreInit()
    {
        ComfyUIBackendExtension.NodeToFeatureMap["AnimaRefAdapter"] = "anima_ref_adapter";
        ComfyUIBackendExtension.NodeToFeatureMap["AnimaRefAdapterLoader"] = "anima_ref_v2";
        ComfyUIBackendExtension.NodeToFeatureMap["SnapRef"] = "anima_ref_adapter";
        ComfyUIBackendExtension.NodeToFeatureMap["SnapRefMixSockets"] = "snapref_native";
    }

    public override void OnInit()
    {
        InstallableFeatures.RegisterInstallableFeature(new(
            "Anima Ref Adapter (ArcAnima v2)",
            "anima_ref_adapter",
            "https://github.com/ArcAnima/ComfyUI-Anima-Ref-Adapter",
            "ArcAnima",
            "This will install ComfyUI-Anima-Ref-Adapter (ArcAnima v2) into ComfyUI.\nDo you wish to install?"
        ));
        InstallableFeatures.RegisterInstallableFeature(new(
            "SnapRef (v3 / Mix / Style / Two Characters)",
            "snapref_native",
            "https://github.com/ArcAnima/SnapRef",
            "ArcAnima",
            "This will install SnapRef (v3 / Mix / Style / Two Characters) into ComfyUI.\nNote: the upstream repo includes a training requirements.txt; if pip fails, copy comfyui/snapref/ manually.\nDo you wish to install?"
        ));
        ScriptFiles.Add("assets/anima_ref_adapter.js");

        AnimaRefGroup = new("Anima Ref Adapter",
            Toggles: true,
            Open: false,
            IsAdvanced: false,
            Description: "Reference-image character and style transfer for Anima (supports both ArcAnima v2 and SnapRef adapters).");

        RefImage = T2IParamTypes.Register<Image>(new(
            Name: "Anima Ref Image",
            Description: "Primary reference image (left character if using two references).",
            Default: "",
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 1
        ));

        RefImage2 = T2IParamTypes.Register<Image>(new(
            Name: "Anima Ref Second Image",
            Description: "Optional second reference image (ArcAnima v2 two-character workflow; stitched to the right of Image 1 via ImageStitch).",
            Default: "",
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 2,
            IsAdvanced: true
        ));

        AdapterLora = T2IParamTypes.Register<string>(new(
            Name: "Anima Ref Adapter LoRA",
            Description: "Adapter safetensors file from your LoRA folder (e.g. snapref_v2a or anima_ref_adapter_v2_r64). Format is auto-detected from metadata.",
            Default: DefaultHfAdapters[0],
            GetValues: _ => GetAdapterLoraList(),
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 3
        ));

        RefMegapixels = T2IParamTypes.Register<double>(new(
            Name: "Anima Ref Megapixels",
            Description: "Target area (MP) for resizing the reference image while preserving aspect ratio. Lower to save VRAM.",
            Default: "1.0",
            Min: 0.25,
            Max: 2.0,
            Step: 0.05,
            ViewType: ParamViewType.SLIDER,
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 4
        ));

        // --- SnapRef Parameters ---
        SnapRefStyleImage = T2IParamTypes.Register<Image>(new(
            Name: "SnapRef Style Image",
            Description: "[SnapRef v2s/v3 only] Art style reference image (used in 'style' or 'mix' mode). Providing this alongside a character image automatically uses SnapRef Mix.",
            Default: "",
            Group: AnimaRefGroup,
            FeatureFlag: "snapref_native",
            OrderPriority: 5
        ));

        SnapRefStyleImage2 = T2IParamTypes.Register<Image>(new(
            Name: "SnapRef Second Style Image",
            Description: "[SnapRef v2s/v3 only] Optional second style reference image (for Style or Mix mode).",
            Default: "",
            Group: AnimaRefGroup,
            FeatureFlag: "snapref_native",
            OrderPriority: 6,
            IsAdvanced: true
        ));

        SnapRefMode = T2IParamTypes.Register<string>(new(
            Name: "SnapRef Mode",
            Description: "[SnapRef only] 'cs' = character & style, 'char' = character only, 'style' = art style only (v2s/v3), 'mix' = character image(s) + style image(s) (v2s/v3).",
            Default: "cs",
            GetValues: _ => ["cs", "char", "style", "mix"],
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 10
        ));

        SnapRefTwoCharacters = T2IParamTypes.Register<bool>(new(
            Name: "SnapRef Two Characters",
            Description: "[SnapRef v3 only] On: Image 1 and Image 2 are two DIFFERENT characters (works in cs, char, and mix). Off: both images are the same character.",
            Default: "false",
            Group: AnimaRefGroup,
            FeatureFlag: "snapref_native",
            OrderPriority: 11
        ));

        SnapRefWeight = T2IParamTypes.Register<double>(new(
            Name: "SnapRef Ref Weight",
            Description: "[SnapRef only] Linear attention weight for Image 1 / Character side (1.0 = trained default, 0.0 = off, 2.0 = twice). Ignored by v2 adapters.",
            Default: "1.0",
            Min: 0.0,
            Max: 2.0,
            Step: 0.05,
            ViewType: ParamViewType.SLIDER,
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 12
        ));

        SnapRefWeight2 = T2IParamTypes.Register<double>(new(
            Name: "SnapRef Second Ref Weight",
            Description: "[SnapRef only] Linear attention weight for Image 2 in non-Mix modes (1.0 = trained default, 0.0 = ignored).",
            Default: "1.0",
            Min: 0.0,
            Max: 2.0,
            Step: 0.05,
            ViewType: ParamViewType.SLIDER,
            Group: AnimaRefGroup,
            FeatureFlag: "snapref_native",
            OrderPriority: 13,
            IsAdvanced: true
        ));

        SnapRefStyleWeight = T2IParamTypes.Register<double>(new(
            Name: "SnapRef Style Weight",
            Description: "[SnapRef Mix only] Linear attention weight for the Style image(s) (1.0 = trained default, 0.0 = off, 2.0 = twice).",
            Default: "1.0",
            Min: 0.0,
            Max: 2.0,
            Step: 0.05,
            ViewType: ParamViewType.SLIDER,
            Group: AnimaRefGroup,
            FeatureFlag: "snapref_native",
            OrderPriority: 14
        ));

        SnapRefMixCharMode = T2IParamTypes.Register<string>(new(
            Name: "SnapRef Mix Character Mode",
            Description: "[SnapRef Mix only] 'Character' lets the style image set the look; 'Character & Style' keeps more of the character image's own look.",
            Default: "Character",
            GetValues: _ => ["Character", "Character & Style"],
            Group: AnimaRefGroup,
            FeatureFlag: "snapref_native",
            OrderPriority: 15,
            IsAdvanced: true
        ));

        SnapRefFidelity = T2IParamTypes.Register<double>(new(
            Name: "SnapRef Fidelity",
            Description: "[SnapRef only] 1.0 = keep every detail of the reference; lower = follow the prompt more freely. Ignored when SnapRef Guidance is on.",
            Default: "1.0",
            Min: 0.0,
            Max: 1.0,
            Step: 0.05,
            ViewType: ParamViewType.SLIDER,
            Group: AnimaRefGroup,
            FeatureFlag: "snapref_native",
            OrderPriority: 16
        ));

        SnapRefCaption = T2IParamTypes.Register<string>(new(
            Name: "SnapRef Ref Caption",
            Description: "[SnapRef non-Mix only] Optional appearance tags describing the reference image. Leave empty for Two Characters.",
            Default: "",
            ViewType: ParamViewType.PROMPT,
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 17,
            IsAdvanced: true
        ));

        SnapRefGuidance = T2IParamTypes.Register<bool>(new(
            Name: "SnapRef Guidance",
            Description: "[SnapRef non-Mix only] Off keeps trained positive-only reference behavior. On applies Ref Guidance, Correction, and Ref End.",
            Default: "false",
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 18,
            IsAdvanced: true
        ));

        // --- ArcAnima v2 / Guidance Parameters ---
        V2Strength = T2IParamTypes.Register<double>(new(
            Name: "Anima Ref v2 Strength",
            Description: "[ArcAnima v2/pilot only] Adapter LoRA multiplier. Ignored by SnapRef.",
            Default: "1.0",
            Min: 0.0,
            Max: 2.0,
            Step: 0.05,
            ViewType: ParamViewType.SLIDER,
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 20
        ));

        RefGuidance = T2IParamTypes.Register<double>(new(
            Name: "Anima Ref Guidance",
            Description: "[v2, or SnapRef w/ Guidance On] Reference CFG scale. 1.0 = no extra model call (faster, weaker); 4.5 = v2 default.",
            Default: "4.5",
            Min: 0.0,
            Max: 20.0,
            Step: 0.1,
            ViewType: ParamViewType.SLIDER,
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 21
        ));

        Correction = T2IParamTypes.Register<string>(new(
            Name: "Anima Ref Correction",
            Description: "[v2, or SnapRef w/ Guidance On] Prevents over-saturation at high guidance (apg, rescale, or none).",
            Default: "apg",
            GetValues: _ => ["apg", "rescale", "none"],
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 22
        ));

        RefEnd = T2IParamTypes.Register<double>(new(
            Name: "Anima Ref End",
            Description: "[v2, or SnapRef w/ Guidance On] Fraction of denoising where extra ref_guidance stops (~0.6 is faster with similar results).",
            Default: "1.0",
            Min: 0.0,
            Max: 1.0,
            Step: 0.01,
            ViewType: ParamViewType.SLIDER,
            Group: AnimaRefGroup,
            FeatureFlag: "anima_ref_adapter",
            OrderPriority: 23
        ));

        // Priority -8 runs right AFTER base model, LoRAs, VAE, and CLIP (-10), and BEFORE KSampler
        WorkflowGenerator.AddStep(g =>
        {
            g.UserInput.TryGet(RefImage, out Image refImg);
            g.UserInput.TryGet(RefImage2, out Image refImg2);
            g.UserInput.TryGet(SnapRefStyleImage, out Image styleImg);
            g.UserInput.TryGet(SnapRefStyleImage2, out Image styleImg2);

            if (refImg is null && styleImg is null)
            {
                return;
            }

            if (!g.UserInput.TryGet(AdapterLora, out string selectedLora) || string.IsNullOrWhiteSpace(selectedLora))
            {
                selectedLora = GetAdapterLoraList().FirstOrDefault() ?? DefaultHfAdapters[0];
            }
            string comfyLoraName = ResolveComfyLoraName(selectedLora, g.ModelFolderFormat, out string rawFilePath);
            AdapterFormat format = GetAdapterFormat(rawFilePath);

            JArray LoadImg(Image img) => [g.CreateNode("SwarmLoadImageB64", new JObject()
            {
                ["image_base64"] = img.AsBase64
            }), 0];

            // --- Native SnapRef v3 / v2s / v2a path (comfyui/snapref) ---
            if (format == AdapterFormat.SnapRef && g.Features.Contains("snapref_native"))
            {
                if (g.CurrentTextEnc is null)
                {
                    throw new SwarmUserErrorException("SnapRef requires an Anima text encoder (CLIP) to be loaded.");
                }
                string mode = g.UserInput.Get(SnapRefMode, "cs");
                bool twoChars = g.UserInput.Get(SnapRefTwoCharacters, false);
                double refWeight = g.UserInput.Get(SnapRefWeight, 1.0);
                double refWeight2 = g.UserInput.Get(SnapRefWeight2, 1.0);
                double styleWeight = g.UserInput.Get(SnapRefStyleWeight, 1.0);
                double fidelity = g.UserInput.Get(SnapRefFidelity, 1.0);

                // Route to SnapRefMixSockets when in 'mix' mode or when a style image is paired with a character image
                bool useMix = mode == "mix" || (mode != "style" && styleImg is not null);
                if (useMix)
                {
                    string charMode = mode switch
                    {
                        "cs" => "Character & Style",
                        "char" => "Character",
                        _ => g.UserInput.Get(SnapRefMixCharMode, "Character")
                    };

                    JObject mixInputs = new()
                    {
                        ["model"] = g.CurrentModel.Path,
                        ["clip"] = g.CurrentTextEnc.Path,
                        ["vae"] = g.CurrentVae.Path,
                        ["adapter"] = comfyLoraName,
                        ["character_mode"] = charMode,
                        ["character_strength"] = refWeight,
                        ["style_strength"] = styleWeight,
                        ["fidelity"] = fidelity,
                        ["two_characters"] = twoChars
                    };
                    if (refImg is not null) mixInputs["character"] = LoadImg(refImg);
                    if (refImg2 is not null) mixInputs["character_2"] = LoadImg(refImg2);
                    if (styleImg is not null) mixInputs["style"] = LoadImg(styleImg);
                    if (styleImg2 is not null) mixInputs["style_2"] = LoadImg(styleImg2);

                    string mixNode = g.CreateNode("SnapRefMixSockets", mixInputs);
                    Logs.Info($"[AnimaRefAdapter] Injected SnapRefMixSockets {mixNode} with adapter='{comfyLoraName}', two_characters={twoChars}");
                    g.CurrentModel = g.CurrentModel.WithPath([mixNode, 0]);
                    return;
                }

                // Single-mode SnapRef (cs, char, or style)
                bool usingStyleSlot = mode == "style" && styleImg is not null;
                Image primaryImg = usingStyleSlot ? styleImg : refImg;
                Image secondaryImg = usingStyleSlot ? styleImg2 : refImg2;
                double w1 = usingStyleSlot ? styleWeight : refWeight;
                double w2 = usingStyleSlot ? styleWeight : refWeight2;
                if (primaryImg is null)
                {
                    return;
                }
                if (w1 <= 0 && (secondaryImg is null || w2 <= 0))
                {
                    return;
                }

                JObject snapInputs = new()
                {
                    ["model"] = g.CurrentModel.Path,
                    ["clip"] = g.CurrentTextEnc.Path,
                    ["vae"] = g.CurrentVae.Path,
                    ["image"] = LoadImg(primaryImg),
                    ["adapter"] = comfyLoraName,
                    ["mode"] = mode,
                    ["ref_in_uncond"] = false,
                    ["ref_megapixels"] = g.UserInput.Get(RefMegapixels, 1.0),
                    ["strength"] = 0.0,
                    ["ref_caption"] = g.UserInput.Get(SnapRefCaption, ""),
                    ["ref_guidance_on"] = g.UserInput.Get(SnapRefGuidance, false),
                    ["ref_guidance"] = Math.Clamp(g.UserInput.Get(RefGuidance, 4.5), 0.0, 15.0),
                    ["correction"] = g.UserInput.Get(Correction, "apg"),
                    ["ref_end"] = g.UserInput.Get(RefEnd, 1.0),
                    ["use_batch"] = false,
                    ["multi_layout"] = "separate",
                    ["weight_1"] = w1,
                    ["weight_2"] = w2,
                    ["weight_3"] = 1.0,
                    ["fidelity"] = fidelity,
                    ["two_characters"] = twoChars
                };
                if (secondaryImg is not null)
                {
                    snapInputs["image_2"] = LoadImg(secondaryImg);
                }

                string snapNode = g.CreateNode("SnapRef", snapInputs);
                Logs.Info($"[AnimaRefAdapter] Injected SnapRef {snapNode} with adapter='{comfyLoraName}', mode='{mode}', two_characters={twoChars}");
                g.CurrentModel = g.CurrentModel.WithPath([snapNode, 0]);
                return;
            }

            // --- Legacy ArcAnima v2 / pilot path (AnimaRefAdapter) ---
            if (!g.Features.Contains("anima_ref_v2"))
            {
                throw new SwarmUserErrorException($"Adapter '{selectedLora}' requires the ComfyUI-Anima-Ref-Adapter backend node to be installed.");
            }
            if (refImg is null)
            {
                return;
            }

            JArray imageOutput = LoadImg(refImg);
            if (refImg2 is not null)
            {
                string stitchNode = g.CreateNode("ImageStitch", new JObject()
                {
                    ["image1"] = imageOutput,
                    ["image2"] = LoadImg(refImg2),
                    ["direction"] = "right",
                    ["match_image_size"] = true,
                    ["spacing_width"] = 0,
                    ["spacing_color"] = "white"
                });
                imageOutput = [stitchNode, 0];
            }

            string legacySnapMode = g.UserInput.Get(SnapRefMode, "cs");
            if (legacySnapMode is not ("cs" or "char"))
            {
                legacySnapMode = "cs";
            }

            JObject adapterInputs = new()
            {
                ["model"] = g.CurrentModel.Path,
                ["vae"] = g.CurrentVae.Path,
                ["image"] = imageOutput,
                ["lora_name"] = comfyLoraName,
                ["ref_guidance"] = g.UserInput.Get(RefGuidance, 4.5),
                ["correction"] = g.UserInput.Get(Correction, "apg"),
                ["strength"] = g.UserInput.Get(V2Strength, 1.0),
                ["ref_end"] = g.UserInput.Get(RefEnd, 1.0),
                ["ref_megapixels"] = g.UserInput.Get(RefMegapixels, 1.0),
                ["snapref_mode"] = legacySnapMode,
                ["ref_caption"] = g.UserInput.Get(SnapRefCaption, ""),
                ["snapref_guidance"] = g.UserInput.Get(SnapRefGuidance, false),
                ["ref_weight"] = g.UserInput.Get(SnapRefWeight, 1.0)
            };
            if (g.CurrentTextEnc is not null)
            {
                adapterInputs["clip"] = g.CurrentTextEnc.Path;
            }

            string adapterNode = g.CreateNode("AnimaRefAdapter", adapterInputs);
            Logs.Info($"[AnimaRefAdapter] Injected AnimaRefAdapter {adapterNode} with lora_name='{comfyLoraName}'");

            g.CurrentModel = g.CurrentModel.WithPath([adapterNode, 0]);
        }, -8);
    }

    private static List<string> GetAdapterLoraList()
    {
        List<string> results = [];
        if (Program.T2IModelSets.TryGetValue("LoRA", out T2IModelHandler loraSet))
        {
            foreach ((string key, T2IModel model) in loraSet.Models.OrderBy(kv => kv.Key))
            {
                if (GetAdapterFormat(model.RawFilePath) != AdapterFormat.None)
                {
                    results.Add(key);
                }
            }
        }
        return results.Count > 0 ? results : [.. DefaultHfAdapters];
    }

    private static AdapterFormat GetAdapterFormat(string filePath)
    {
        if (string.IsNullOrEmpty(filePath)
            || !filePath.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(filePath))
        {
            return AdapterFormat.None;
        }

        long mtime = File.GetLastWriteTimeUtc(filePath).Ticks;
        if (MetadataCache.TryGetValue(filePath, out var cached) && cached.Mtime == mtime)
        {
            return cached.Format;
        }

        AdapterFormat format = CheckSafetensorsMetadata(filePath);
        MetadataCache[filePath] = (mtime, format);
        return format;
    }

    private static AdapterFormat CheckSafetensorsMetadata(string filePath)
    {
        try
        {
            using FileStream fs = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Span<byte> lenBuf = stackalloc byte[8];
            if (fs.Read(lenBuf) != 8)
            {
                return AdapterFormat.None;
            }

            ulong headerLen = BitConverter.ToUInt64(lenBuf);
            if (headerLen == 0 || headerLen > 64UL * 1024 * 1024)
            {
                return AdapterFormat.None;
            }

            byte[] headerBytes = new byte[headerLen];
            fs.ReadExactly(headerBytes);
            JObject header = JObject.Parse(Encoding.UTF8.GetString(headerBytes));

            if (header["__metadata__"] is not JObject meta)
            {
                return AdapterFormat.None;
            }

            // ArcAnima v2 / slotted adapters
            if (meta["anima_ref_adapter"] is not null)
            {
                return AdapterFormat.Legacy;
            }

            // SnapRef anima_ref_kv/1 adapters
            string snapRaw = meta["snapref"]?.ToString() ?? meta["anima_ref_kv"]?.ToString();
            if (!string.IsNullOrEmpty(snapRaw))
            {
                JObject snapMeta = JObject.Parse(snapRaw);
                if (snapMeta["format"]?.ToString() == "anima_ref_kv/1")
                {
                    return AdapterFormat.SnapRef;
                }
            }
        }
        catch
        {
            // Ignore unreadable or malformed files
        }

        return AdapterFormat.None;
    }

    private static string ResolveComfyLoraName(string selected, string folderFormat, out string rawFilePath)
    {
        rawFilePath = null;
        if (Program.T2IModelSets.TryGetValue("LoRA", out T2IModelHandler loraSet))
        {
            if (loraSet.Models.TryGetValue(selected, out T2IModel model))
            {
                rawFilePath = model.RawFilePath;
                return model.ToString(folderFormat);
            }
            string noExt = selected.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase)
                ? selected[..^".safetensors".Length]
                : selected;
            if (loraSet.Models.TryGetValue(noExt, out model))
            {
                rawFilePath = model.RawFilePath;
                return model.ToString(folderFormat);
            }
        }
        return selected;
    }
}
