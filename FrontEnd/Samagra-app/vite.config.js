 import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'
import tailwindcss from '@tailwindcss/vite'

export default defineConfig({
  plugins: [tailwindcss(), react()],
  server: {
    proxy: {
      // Shipping service pehle — zyada specific prefix pehle match hona chahiye,
      // warna generic '/api' sab kuch monolith ko bhej dega.
      '/api/shipments': {
        target: 'http://localhost:5110',
        changeOrigin: true,
      },
      // Demo data bhi Shipping service se aata hai (anonymous endpoints).
      '/api/demo': {
        target: 'http://localhost:5110',
        changeOrigin: true,
      },
      '/api': {
        target: 'http://localhost:5109',
        changeOrigin: true,
      },
    },
  },
})