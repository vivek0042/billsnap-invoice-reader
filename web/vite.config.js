import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  server: { proxy: { '/api': 'http://localhost:5120' } },
  // The .NET app serves the built files, so one deployment holds both.
  build: { outDir: '../api/wwwroot', emptyOutDir: true },
});
