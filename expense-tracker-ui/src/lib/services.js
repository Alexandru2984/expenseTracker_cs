// Names, categories and account pages only. Prices change often, so the person always types their own.
export const services = [
  ['Netflix', 'Streaming', 'https://www.netflix.com/account'], ['Spotify', 'Muzică', 'https://www.spotify.com/account'],
  ['YouTube Premium', 'Streaming', 'https://www.youtube.com/paid_memberships'], ['HBO Max', 'Streaming', 'https://www.hbomax.com'],
  ['Disney+', 'Streaming', 'https://www.disneyplus.com'], ['Prime Video', 'Streaming', 'https://www.primevideo.com'],
  ['SkyShowtime', 'Streaming', 'https://www.skyshowtime.com'], ['VOYO', 'Streaming', 'https://www.voyo.ro'],
  ['Apple Music', 'Muzică', 'https://music.apple.com'], ['iCloud+', 'Stocare', 'https://www.icloud.com'],
  ['Google One', 'Stocare', 'https://one.google.com'], ['Dropbox', 'Stocare', 'https://www.dropbox.com'],
  ['Microsoft 365', 'Software', 'https://account.microsoft.com'], ['Adobe Creative Cloud', 'Software', 'https://account.adobe.com'],
  ['Canva', 'Software', 'https://www.canva.com'], ['Notion', 'Software', 'https://www.notion.so'],
  ['ChatGPT', 'Software', 'https://chatgpt.com'], ['Claude', 'Software', 'https://claude.ai'], ['GitHub', 'Software', 'https://github.com/settings/billing'],
  ['Digi', 'Telefon și internet', 'https://www.digi.ro'], ['Orange', 'Telefon și internet', 'https://www.orange.ro'], ['Vodafone', 'Telefon și internet', 'https://www.vodafone.ro'],
  ['PlayStation Plus', 'Jocuri', 'https://www.playstation.com'], ['Xbox Game Pass', 'Jocuri', 'https://www.xbox.com'], ['Nintendo Switch Online', 'Jocuri', 'https://www.nintendo.com'],
  ['Audible', 'Cărți', 'https://www.audible.com'], ['Storytel', 'Cărți', 'https://www.storytel.com'], ['Duolingo', 'Educație', 'https://www.duolingo.com'],
  ['LinkedIn Premium', 'Carieră', 'https://www.linkedin.com'], ['7card', 'Sport', 'https://www.7card.ro'], ['World Class', 'Sport', 'https://www.worldclass.ro'],
  ['Hetzner', 'Hosting', 'https://www.hetzner.com'], ['DigitalOcean', 'Hosting', 'https://www.digitalocean.com'], ['Cloudflare', 'Hosting', 'https://dash.cloudflare.com']
].map(([name, category, url]) => ({ name, category, url }))
