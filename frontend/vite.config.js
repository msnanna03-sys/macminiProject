import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      // changeOrigin을 끄면 다른 기기에서 열어도 백엔드의 Origin 검사를 통과한다.
      '/api': { target: 'http://localhost:5224', changeOrigin: false },
    },
  },
})
