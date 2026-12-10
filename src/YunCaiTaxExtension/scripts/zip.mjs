import { deflateRawSync } from 'node:zlib'
import { readFile, readdir, stat } from 'node:fs/promises'
import { join, relative, sep } from 'node:path'

/**
 * 极简 ZIP 打包器：只用 Node 内置 zlib，零外部依赖。
 *
 * 为什么不用 tar：GNU tar 不支持输出 zip（-a 只会按后缀选 gzip/bzip2），
 * Windows Git Bash 默认也没有 zip 命令。商店只认 zip，所以这里手写最小实现：
 * 本地文件头 + 中央目录 + 结束记录，条目一律 deflate 压缩。
 *
 * 时间戳固定，保证同样输入产出同样字节（可复现构建，便于比对上传包）。
 */

const CRC_TABLE = (() => {
  const table = new Int32Array(256)
  for (let i = 0; i < 256; i++) {
    let c = i
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1
    table[i] = c
  }
  return table
})()

function crc32(buf) {
  let c = 0 ^ -1
  for (let i = 0; i < buf.length; i++) c = (c >>> 8) ^ CRC_TABLE[(c ^ buf[i]) & 0xff]
  return (c ^ -1) >>> 0
}

// DOS 时间：固定为 2020-01-01 00:00:00，保证可复现。
const DOS_TIME = 0
const DOS_DATE = ((2020 - 1980) << 9) | (1 << 5) | 1

/**
 * 把若干文件打成 zip。
 * @param {string} outPath 输出路径
 * @param {string[]} files 相对 baseDir 的文件路径（目录会递归展开）
 * @param {string} baseDir 相对路径的基准目录
 * @returns {Promise<{size:number, entries:string[]}>}
 */
export async function createZip(outPath, files, baseDir) {
  /** @type {{name:string, data:Buffer, crc:number, compressed:Buffer}[]} */
  const entries = []

  for (const entry of files) {
    const abs = join(baseDir, entry)
    const info = await stat(abs)
    if (info.isDirectory()) {
      // 递归展开：_locales/zh_CN/messages.json 这类嵌套目录也要能打进去。
      entries.push(...(await collectDir(abs, baseDir)))
    } else {
      entries.push(...(await collect(abs, baseDir)))
    }
  }

  const chunks = []
  const central = []
  let offset = 0

  for (const entry of entries) {
    const nameBuf = Buffer.from(entry.name, 'utf8')
    const crc = crc32(entry.data)
    const compressed = deflateRawSync(entry.data, { level: 9 })

    // 本地文件头
    const local = Buffer.alloc(30)
    local.writeUInt32LE(0x04034b50, 0)
    local.writeUInt16LE(20, 4) // version needed
    local.writeUInt16LE(0, 6) // flags
    local.writeUInt16LE(8, 8) // method: deflate
    local.writeUInt16LE(DOS_TIME, 10)
    local.writeUInt16LE(DOS_DATE, 12)
    local.writeUInt32LE(crc, 14)
    local.writeUInt32LE(compressed.length, 18)
    local.writeUInt32LE(entry.data.length, 22)
    local.writeUInt16LE(nameBuf.length, 26)
    local.writeUInt16LE(0, 28)
    chunks.push(local, nameBuf, compressed)

    // 中央目录记录
    const dir = Buffer.alloc(46)
    dir.writeUInt32LE(0x02014b50, 0)
    dir.writeUInt16LE(20, 4) // version made by
    dir.writeUInt16LE(20, 6) // version needed
    dir.writeUInt16LE(0, 8)
    dir.writeUInt16LE(8, 10)
    dir.writeUInt16LE(DOS_TIME, 12)
    dir.writeUInt16LE(DOS_DATE, 14)
    dir.writeUInt32LE(crc, 16)
    dir.writeUInt32LE(compressed.length, 20)
    dir.writeUInt32LE(entry.data.length, 24)
    dir.writeUInt16LE(nameBuf.length, 28)
    dir.writeUInt16LE(0, 30) // extra
    dir.writeUInt16LE(0, 32) // comment
    dir.writeUInt16LE(0, 34) // disk
    dir.writeUInt16LE(0, 36) // internal attrs
    dir.writeUInt32LE(0, 38) // external attrs
    dir.writeUInt32LE(offset, 42)
    central.push(dir, nameBuf)

    offset += local.length + nameBuf.length + compressed.length
  }

  const centralBuf = Buffer.concat(central)

  // 中央目录结束记录
  const end = Buffer.alloc(22)
  end.writeUInt32LE(0x06054b50, 0)
  end.writeUInt16LE(0, 4)
  end.writeUInt16LE(0, 6)
  end.writeUInt16LE(entries.length, 8)
  end.writeUInt16LE(entries.length, 10)
  end.writeUInt32LE(centralBuf.length, 12)
  end.writeUInt32LE(offset, 16)
  end.writeUInt16LE(0, 20)

  const zip = Buffer.concat([...chunks, centralBuf, end])
  await (await import('node:fs/promises')).writeFile(outPath, zip)

  return { size: zip.length, entries: entries.map((e) => e.name) }
}

async function collect(absPath, baseDir) {
  const data = await readFile(absPath)
  const name = relative(baseDir, absPath).split(sep).join('/')
  return [{ name, data, crc: 0, compressed: Buffer.alloc(0) }]
}

/** 递归收集目录下的所有文件。 */
async function collectDir(absDir, baseDir) {
  const out = []
  for (const child of await readdir(absDir)) {
    const abs = join(absDir, child)
    const info = await stat(abs)
    if (info.isDirectory()) {
      out.push(...(await collectDir(abs, baseDir)))
    } else {
      out.push(...(await collect(abs, baseDir)))
    }
  }
  return out
}
