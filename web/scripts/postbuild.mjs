// 构建后处理：把 dist/index.html 压缩成 .gz 写回示例宿主的 WebUI 目录。
// .NET 构建时该文件会作为 EmbeddedResource 嵌入程序集（见 RuleCraft.Wms.Host.csproj），
// 运行期由 DesignerPageEndpoints 从嵌入资源读取，客户端支持 gzip 就发压缩体，否则回退明文。
import { gzipSync } from 'node:zlib'
import { mkdirSync, readFileSync, writeFileSync, rmSync, existsSync, statSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const here = dirname(fileURLToPath(import.meta.url))
const projectRoot = resolve(here, '..')
const repoRoot = resolve(projectRoot, '..')

const source = resolve(projectRoot, 'dist/index.html')
const targetDir = resolve(repoRoot, 'samples/RuleCraft.Wms.Host/WebUI')
const target = resolve(targetDir, 'index.html')

const kb = (bytes) => `${(bytes / 1024).toFixed(1)} KB`

let html
try {
  html = readFileSync(source)
} catch {
  console.error(`[postbuild] 找不到构建产物：${source}`)
  process.exit(1)
}

mkdirSync(targetDir, { recursive: true })

// 只保留 gzip 预压缩版本；旧的未压缩 index.html 不落盘。
for (const stale of [target, `${target}.br`]) {
  if (existsSync(stale)) {
    rmSync(stale)
  }
}

const gzip = gzipSync(html, { level: 9 })
writeFileSync(`${target}.gz`, gzip)

console.log(`[postbuild] index.html   ${kb(html.length)}（仅参与压缩，不落盘）`)
console.log(`[postbuild]  gzip        ${kb(statSync(`${target}.gz`).size)}`)
console.log(`[postbuild] 输出目录     ${targetDir}`)
