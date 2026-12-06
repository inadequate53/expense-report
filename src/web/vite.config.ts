import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Режим разработки: интерфейс на http://127.0.0.1:5173, запросы /api уходят в ASP.NET Core.
// Сборка кладётся в wwwroot API, чтобы приложение работало с одного адреса http://127.0.0.1:5080.
export default defineConfig({
  plugins: [react()],
  server: {
    host: '127.0.0.1',
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': 'http://127.0.0.1:5080',
    },
  },
  build: {
    outDir: '../ExpenseReport.Api/wwwroot',
    emptyOutDir: true,
  },
})
