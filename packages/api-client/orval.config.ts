import { defineConfig } from 'orval';

/**
 * Generated from the approved contract at contracts/openapi.json.
 * Never hand-edit src/generated; run `pnpm --filter @duovita/api-client generate`.
 */
export default defineConfig({
  duovita: {
    input: '../../contracts/openapi.json',
    output: {
      target: './src/generated',
      client: 'react-query',
      mode: 'tags-split',
      schemas: './src/generated/model',
      clean: true,
      override: {
        mutator: {
          path: './src/http.ts',
          name: 'request'
        }
      }
    }
  }
});
