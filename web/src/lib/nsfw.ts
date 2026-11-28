/**
 * NSFW check for images uploaded from the website (profile pictures). Posts are published from
 * the apps, which run their own check. Only the small MobileNetV2 model (~3.5 MB) is bundled,
 * and it is downloaded the first time someone uploads a picture.
 */
type Model = Awaited<ReturnType<typeof import('nsfwjs/core').load>>;
let model: Promise<Model> | null = null;

function loadModel(): Promise<Model> {
  return Promise.all([import('nsfwjs/core'), import('nsfwjs/models/mobilenet_v2')]).then(([core, mobilenet]) =>
    core.load('MobileNetV2', { modelDefinitions: [mobilenet.MobileNetV2Model] }),
  );
}

export async function nsfwScore(blob: Blob): Promise<number> {
  model ??= loadModel();
  const nsfw = await model;
  const bitmap = await createImageBitmap(blob);
  const canvas = document.createElement('canvas');
  canvas.width = bitmap.width;
  canvas.height = bitmap.height;
  canvas.getContext('2d')!.drawImage(bitmap, 0, 0);
  bitmap.close();
  const predictions = await nsfw.classify(canvas);
  return predictions
    .filter((p) => p.className === 'Porn' || p.className === 'Hentai' || p.className === 'Sexy')
    .reduce((sum, p) => sum + p.probability, 0);
}

export const NSFW_THRESHOLD = 0.5;
