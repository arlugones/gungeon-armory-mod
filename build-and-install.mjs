// Compila GungeonArmoryMod.cs con csc.exe (Framework64 v3.5 / CLR v2.0.50727)
// y lo instala en <ETG_DIR>\BepInEx\plugins\GungeonArmoryMod.dll
import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, statSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const MOD_DIR = dirname(fileURLToPath(import.meta.url));
const GAME_DIR = process.env.ETG_DIR || 'D:\\games\\EnterTheGungeon';
const MANAGED = resolve(GAME_DIR, 'EtG_Data', 'Managed');
const BEPINEX_DLL = resolve(GAME_DIR, 'BepInEx', 'core', 'BepInEx.dll');
const PLUGINS_DIR = resolve(GAME_DIR, 'BepInEx', 'plugins');
const CSC = 'C:\\Windows\\Microsoft.NET\\Framework64\\v3.5\\csc.exe';
const SRC = resolve(MOD_DIR, 'GungeonArmoryMod.cs');
const OUT_DIR = resolve(MOD_DIR, 'dist');
const OUT_DLL = resolve(OUT_DIR, 'GungeonArmoryMod.dll');

if (!existsSync(CSC)) throw new Error(`No se encontró el compilador C#: ${CSC}`);
if (!existsSync(BEPINEX_DLL)) throw new Error(`No se encontró BepInEx.dll en ${BEPINEX_DLL}`);
if (!existsSync(MANAGED)) throw new Error(`No se encontró la carpeta Managed: ${MANAGED}`);

mkdirSync(OUT_DIR, { recursive: true });
mkdirSync(PLUGINS_DIR, { recursive: true });

const refs = [
  resolve(MANAGED, 'mscorlib.dll'),
  resolve(MANAGED, 'System.dll'),
  resolve(MANAGED, 'System.Core.dll'),
  resolve(MANAGED, 'UnityEngine.dll'),
  resolve(MANAGED, 'UnityEngine.CoreModule.dll'),
  resolve(MANAGED, 'UnityEngine.IMGUIModule.dll'),
  resolve(MANAGED, 'UnityEngine.TextRenderingModule.dll'),
  resolve(MANAGED, 'Assembly-CSharp.dll'),
  BEPINEX_DLL,
];

for (const r of refs) {
  if (!existsSync(r)) throw new Error(`Falta referencia requerida: ${r}`);
}

const args = [
  '/nologo',
  '/target:library',
  '/nostdlib',
  '/noconfig',
  '/optimize+',
  '/codepage:65001',
  `/out:${OUT_DLL}`,
  ...refs.map((r) => `/r:${r}`),
  SRC,
];

console.log('» Compilando GungeonArmoryMod.cs…');
execFileSync(CSC, args, { stdio: 'inherit' });

const dest = resolve(PLUGINS_DIR, 'GungeonArmoryMod.dll');
copyFileSync(OUT_DLL, dest);
console.log(`» Compilado e instalado (${statSync(OUT_DLL).size} bytes):`);
console.log(`  Local: ${OUT_DLL}`);
console.log(`  Juego: ${dest}`);
