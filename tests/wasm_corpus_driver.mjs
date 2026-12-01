import fs from 'node:fs'
import path from 'node:path'
import { pathToFileURL } from 'node:url'

// Exercise the browser build under Node with its binary supplied explicitly.
// No browser filesystem or network behavior is needed by the converter.
const [modulePath, manifest] = process.argv.slice(2)
globalThis.window = {}
const { default: createModule } = await import(pathToFileURL(path.resolve(modulePath)))
const module = await createModule({ wasmBinary: fs.readFileSync(modulePath.replace(/\.m?js$/, '.wasm')) })
const writeLine = text => new Promise((resolve, reject) => {
  process.stdout.write(text + '\n', error => error ? reject(error) : resolve())
})
for (const line of fs.readFileSync(manifest, 'utf8').trimEnd().split('\n')) {
  const [file, ...options] = line.split('\t')
  if (options.some(option => !['--combo', '--no-combo', '--combo-count'].includes(option))) {
    throw new Error(`WASM ABI does not expose option: ${options.join(' ')}`)
  }
  const input = module.stringToNewUTF8(fs.readFileSync(file, 'utf8'))
  let output = 0
  try {
    if (options.includes('--combo-count')) {
      const count = module._sus_combo_count(input)
      await writeLine(count < 0 ? 'ERROR\tconverter failed' : `OK\t${count}`)
    } else {
      output = module._sus_to_json(input, options.includes('--combo') ? 1 : 0)
      const json = module.UTF8ToString(output)
      const result = JSON.parse(json)
      await writeLine(result.error ? `ERROR\t${result.error}` : `OK\t${json}`)
    }
  } catch (error) {
    await writeLine(`ERROR\t${String(error).replace(/[\r\n]/g, ' ')}`)
  } finally {
    if (output) module._sus_free(output)
    module._free(input)
  }
}
