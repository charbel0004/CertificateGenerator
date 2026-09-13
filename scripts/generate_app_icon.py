from __future__ import annotations

import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter


def rounded_rectangle(draw: ImageDraw.ImageDraw, box: tuple[int, int, int, int], radius: int, fill, outline=None, width: int = 1) -> None:
    draw.rounded_rectangle(box, radius=radius, fill=fill, outline=outline, width=width)


def draw_certificate_icon(size: int = 1024) -> Image.Image:
    image = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)

    bg_top = (246, 239, 224, 255)
    bg_bottom = (222, 211, 186, 255)
    for y in range(size):
        ratio = y / max(size - 1, 1)
        color = tuple(
            int(bg_top[i] * (1 - ratio) + bg_bottom[i] * ratio)
            for i in range(4)
        )
        draw.line((0, y, size, y), fill=color)

    shadow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    shadow_draw = ImageDraw.Draw(shadow)
    shadow_draw.rounded_rectangle(
        (170, 120, 854, 770),
        radius=58,
        fill=(0, 0, 0, 150),
    )
    shadow = shadow.filter(ImageFilter.GaussianBlur(28))
    image.alpha_composite(shadow, (0, 0))

    cert_box = (140, 90, 884, 760)
    rounded_rectangle(draw, cert_box, radius=56, fill=(255, 252, 246, 255), outline=(44, 39, 31, 255), width=16)
    rounded_rectangle(draw, (165, 115, 859, 735), radius=42, fill=None, outline=(140, 125, 100, 255), width=5)

    corner_size = 62
    for left, top in ((140, 90), (822, 90), (140, 698), (822, 698)):
        inner = Image.new("RGBA", (corner_size, corner_size), (0, 0, 0, 0))
        inner_draw = ImageDraw.Draw(inner)
        inner_draw.pieslice((0, 0, corner_size * 2, corner_size * 2), 180, 270, fill=(255, 252, 246, 255), outline=(44, 39, 31, 255), width=16)
        if left > size // 2:
            inner = inner.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        if top > size // 2:
            inner = inner.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
        image.alpha_composite(inner, (left, top))

    text_color = (32, 28, 24, 255)
    draw.arc((250, 155, 774, 400), start=185, end=355, fill=text_color, width=18)
    draw.line((275, 305, 750, 305), fill=text_color, width=18)
    draw.line((512, 185, 512, 360), fill=text_color, width=18)

    seal_center = (512, 620)
    outer_r = 110
    inner_r = 82
    ribbon_color = (204, 40, 40, 255)
    gold_outer = (229, 191, 77, 255)
    gold_inner = (189, 145, 32, 255)

    ribbon = [(452, 672), (490, 820), (512, 770), (534, 820), (572, 672)]
    draw.polygon(ribbon[:3], fill=ribbon_color)
    draw.polygon(ribbon[2:], fill=(168, 28, 28, 255))

    points = []
    for index in range(24):
        angle = (math.pi * 2 * index) / 24 - math.pi / 2
        radius = outer_r if index % 2 == 0 else outer_r - 20
        points.append(
            (
                seal_center[0] + math.cos(angle) * radius,
                seal_center[1] + math.sin(angle) * radius,
            )
        )
    draw.polygon(points, fill=gold_outer)
    draw.ellipse(
        (
            seal_center[0] - inner_r,
            seal_center[1] - inner_r,
            seal_center[0] + inner_r,
            seal_center[1] + inner_r,
        ),
        fill=gold_inner,
        outline=(255, 233, 170, 255),
        width=8,
    )
    draw.ellipse(
        (
            seal_center[0] - 48,
            seal_center[1] - 48,
            seal_center[0] + 48,
            seal_center[1] + 48,
        ),
        fill=(238, 201, 90, 255),
    )

    return image


def main() -> int:
    if len(sys.argv) != 2:
        print("usage: generate_app_icon.py <output-png>", file=sys.stderr)
        return 1

    output_path = Path(sys.argv[1])
    output_path.parent.mkdir(parents=True, exist_ok=True)
    draw_certificate_icon().save(output_path, format="PNG")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
