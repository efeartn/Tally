// Offline checks for the two public download surfaces. Run with node --test scripts/site.test.mjs.
import { strict as assert } from "node:assert";
import { existsSync, readFileSync } from "node:fs";
import { test } from "node:test";

const root = new URL("../", import.meta.url);
const read = path => readFileSync(new URL(path, root), "utf8");
const site = read("docs/index.html");
const script = read("docs/app.js");
const readme = read("README.md");

test("README and site offer every package in the release checksum manifest", () => {
  const workflow = read(".github/workflows/release.yml");
  const manifest = workflow.match(/\$artifacts = @\(([^)]+)\)/)[1];
  const names = [...manifest.matchAll(/"(Tally-[^"]+)"/g)].map(match => match[1]);
  assert.ok(names.length > 0);
  for (const text of [site, readme]) {
    const packages = [...text.matchAll(/github\.com\/efeartn\/Tally\/releases\/latest\/download\/(Tally-[\w.-]+)/g)];
    assert.deepEqual(packages.map(match => match[1]).sort(), [...names].sort());
    assert.match(text, /releases\/latest\/download\/SHA256SUMS\.txt/);
  }
});

test("preview tabs have matching app screenshots in the website and README", () => {
  const tabs = [...site.matchAll(/data-shot="(\w+)"/g)].map(match => match[1]);
  assert.deepEqual(tabs, ["library", "achievements", "idler", "settings"]);
  for (const tab of tabs) {
    const file = "assets/screenshots/" + tab + ".png";
    assert.ok(script.includes(file) && readme.includes(file), file);
    assert.deepEqual(readFileSync(new URL(file, root)), readFileSync(new URL("docs/" + file, root)));
  }
});

test("local navigation, assets and styles resolve without third-party fonts", () => {
  for (const [, path] of site.matchAll(/(?:href|src)="([^"]+)"/g)) {
    if (path.startsWith("#")) assert.ok(site.includes('id="' + path.slice(1) + '"'), path);
    else if (!path.startsWith("https://")) assert.ok(existsSync(new URL("docs/" + path, root)), path);
  }
  const css = read("docs/styles.css");
  for (const [, path] of css.matchAll(/url\("([^"]+)"\)/g)) {
    assert.ok(existsSync(new URL("docs/" + path, root)), path);
  }
  assert.doesNotMatch(site + css, /fonts\.googleapis\.com|fonts\.gstatic\.com/);
});

test("website metadata, lightbox dialog, and download card data attributes are consistent", () => {
  assert.match(site, /<meta name="theme-color" content="#070918" \/>/);
  assert.match(site, /og-card\.png\?v=0\.9\.0/);
  assert.match(site, /<dialog id="lightbox"/);
  const cards = [...site.matchAll(/data-file="(Tally-[\w.-]+)" href="https:\/\/github\.com\/efeartn\/Tally\/releases\/latest\/download\/(Tally-[\w.-]+)"/g)];
  assert.equal(cards.length, 7);
  for (const [, dataFile, hrefFile] of cards) {
    assert.equal(dataFile, hrefFile);
  }
});
