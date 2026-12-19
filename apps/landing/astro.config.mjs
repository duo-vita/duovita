import { defineConfig } from 'astro/config';
import tailwindcss from '@tailwindcss/vite';

// Static output only: the landing must build and run without any API.
export default defineConfig({
  output: 'static',
  site: 'https://duovita.example',
  trailingSlash: 'ignore',
  vite: {
    plugins: [tailwindcss()]
  }
});
