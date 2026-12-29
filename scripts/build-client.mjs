import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = dirname(dirname(fileURLToPath(import.meta.url)));
const templatePath = join(root, 'client', 'client.template.js');
const imagePath = join(root, 'examples', 'plugin_mounting_plate.png');
const outputPath = join(root, 'client', 'client.js');
const placeholder = '__SW_EXAMPLE_DATA_URI__';

if (!existsSync(templatePath)) throw new Error(`Missing client template: ${templatePath}`);
if (!existsSync(imagePath)) throw new Error(`Missing example drawing: ${imagePath}`);

const template = readFileSync(templatePath, 'utf8');
if (!template.includes(`'${placeholder}'`)) throw new Error(`The template must contain '${placeholder}'.`);

const dataUri = 'data:image/png;base64,' + readFileSync(imagePath).toString('base64');
const output = template.replace(placeholder, () => dataUri);
writeFileSync(outputPath, output, 'utf8');
console.log(`Built ${outputPath} (${Buffer.byteLength(output)} bytes, example image ${dataUri.length} chars as data URI)`);
