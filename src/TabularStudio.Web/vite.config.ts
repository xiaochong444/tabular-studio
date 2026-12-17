import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import path from 'path';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://127.0.0.1:5280',
      '/mcp': 'http://127.0.0.1:5280'
    }
  },
  build: {
    outDir: path.resolve(__dirname, '../TabularStudio.Server/wwwroot'),
    emptyOutDir: true
  }
});
