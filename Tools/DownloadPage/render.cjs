// Render the static download root from the same art and version as the released Windows client.
const fs = require('node:fs')
const path = require('node:path')
const root = path.resolve(process.argv[2])
const files = fs.readdirSync(path.join(root, 'downloads'))
const match = files[0]?.match(/^IRLMMO-Setup-(\d+\.\d+\.\d+)-x64\.msi$/)
if (!match || files.length !== 1) throw new Error('Expected one versioned MSI in downloads.')
const size = fs.statSync(path.join(root, 'downloads', files[0])).size
const account = JSON.parse(fs.readFileSync(path.resolve(__dirname, '../../Client/Content/ui/Account.editor.json'), 'utf8').replace(/^\uFEFF/, ''))
fs.mkdirSync(path.join(root, 'art'), { recursive:true })
for (const key of ['valley','compass']) {
  const data = Buffer.from(account.images[key], 'base64')
  if (data.readUInt32BE(0) !== 0x89504e47) throw new Error('Expected original PNG art.')
  fs.writeFileSync(path.join(root, 'art', key + '.png'), data)
}
const page = fs.readFileSync(path.join(__dirname, 'index.template.html'), 'utf8')
  .replace('{{VERSION}}', match[1]).replace('{{MSI}}', files[0]).replace('{{SIZE}}', Math.ceil(size / 1e6))
if (page.includes('{{')) throw new Error('Incomplete release information.')
fs.writeFileSync(path.join(root, 'index.html'), page)
