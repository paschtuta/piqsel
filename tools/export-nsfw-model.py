"""Exports Marqo/nsfw-image-detection-384 (Apache-2.0) to ONNX for the Piqsel apps.

The model is a ViT-tiny at 384x384. Input: float32 [1, 3, 384, 384], RGB, (pixel/255 - 0.5) / 0.5.
Output: logits [1, 2] for (NSFW, SFW). The exported graph appends a softmax, so the output is
already probabilities.

Usage: python -I export-nsfw-model.py <output.onnx>
"""
import sys

import numpy as np
import onnxruntime as ort
import timm
import torch


class WithSoftmax(torch.nn.Module):
    def __init__(self, model: torch.nn.Module):
        super().__init__()
        self.model = model

    def forward(self, x: torch.Tensor) -> torch.Tensor:
        return torch.softmax(self.model(x), dim=-1)


def main(out_path: str) -> None:
    model = timm.create_model("hf_hub:Marqo/nsfw-image-detection-384", pretrained=True).eval()
    assert model.pretrained_cfg["label_names"] == ["NSFW", "SFW"]
    wrapped = WithSoftmax(model).eval()

    dummy = torch.randn(1, 3, 384, 384)
    torch.onnx.export(wrapped, (dummy,), out_path, input_names=["pixels"], output_names=["probs"],
                      opset_version=17, dynamo=False)

    # Verify the ONNX graph matches PyTorch.
    with torch.no_grad():
        expected = wrapped(dummy).numpy()
    session = ort.InferenceSession(out_path, providers=["CPUExecutionProvider"])
    actual = session.run(None, {"pixels": dummy.numpy()})[0]
    print("max difference vs PyTorch:", float(np.abs(expected - actual).max()))
    print("output:", actual)


if __name__ == "__main__":
    main(sys.argv[1])
