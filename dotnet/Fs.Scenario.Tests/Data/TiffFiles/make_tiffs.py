# Writes the small TIFF files of TiffTests.cs with Pillow (libtiff), an encoder independent of the reader under test.
# Run in this folder: python make_tiffs.py
import struct
from PIL import Image


def value(x, y):
    return (x * x * 31 + y * 17 + x * y) % 251


def save(name, mode, w, h, pixels, compression, predictor=None):
    im = Image.new(mode, (w, h))
    im.putdata(pixels)
    info = {278: h if name == 'lzw.tif' else 16}
    if predictor:
        info[317] = predictor
    im.save(name, compression=compression, tiffinfo=info)


# Varied values, so the LZW codes grow past 9 bits and the table is cleared.
save('lzw.tif', 'L', 96, 96, [value(x, y) for y in range(96) for x in range(96)], 'tiff_lzw')
save('deflate-predictor2.tif', 'L', 64, 40, [value(x, y) for y in range(40) for x in range(64)], 'tiff_adobe_deflate', 2)
save('packbits.tif', 'L', 64, 40, [value(x // 9, y) for y in range(40) for x in range(64)], 'packbits')
save('float-predictor3.tif', 'F', 48, 24, [value(x, y) / 8 - 3 for y in range(24) for x in range(48)], 'tiff_adobe_deflate', 3)
