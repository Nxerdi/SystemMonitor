import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [react()],
  // без этого vitest подменяет любой импорт .css пустышкой, и тест тем,
  // который читает styles.css через ?raw, молча проверял бы пустую строку
  test: { css: true },
  build: {
    outDir: '../src/SystemMonitor/wwwroot',
    emptyOutDir: true,
    chunkSizeWarningLimit: 900,
    target: 'es2020'
  },
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://127.0.0.1:8080',
      '/health': 'http://127.0.0.1:8080',
      '/ws': { target: 'ws://127.0.0.1:8080', ws: true }
    }
  }
});
