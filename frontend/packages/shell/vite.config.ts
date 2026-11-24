import { defineConfig } from 'vite';

export default defineConfig({
  envDir: '../../..',                      // общий .env в корне репо
  server: { port: 5173, strictPort: true } // CORS бека настроен строго под 5173
});