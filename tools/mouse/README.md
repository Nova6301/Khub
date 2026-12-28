# The mouse of the input test

`assets/mouse-*.png` are pictures of "White Logitech G305" by lengko (https://sketchfab.com/3d-models/white-logitech-g305-be26b2d7187f49459cfeef60c7c3272e, CC BY 4.0). Changed: the logo is removed, the model is laid flat and the wheel has notches so that its turning can be seen.

To make them again: download the model as glTF, unpack it to `src`, make `top.rgb`, `bot.rgb` and `topr.rgb` (base colour of the top and of the bottom, roughness of the top; 2048 x 2048, raw rgb24) with ffmpeg, then run `prep.js`. `run.js <port> '[{"n":"base","q":"s=1000"}]'` draws `render.html` in Edge without a window; the modes are base, lit, ids, wid and wlit. `pack.js <folder>` puts the pictures together. The wheel needs `fbase0` to `fbase9` and `fwlit0` to `fwlit9`, turned by 1.5 degrees each, cut out at cx=232, cy=356, 144 x 144.
