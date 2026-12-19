import { afterEach, describe, expect, it } from 'vitest';
import { initI18n } from '../i18n';
import i18n from '../i18n';
import { applyDocumentMetadata, bindDocumentMetadata } from './documentMetadata';

describe('document metadata', () => {
  afterEach(async () => {
    await initI18n('ru');
  });

  it('localizes the document title, description and lang attribute', async () => {
    document.head.insertAdjacentHTML(
      'beforeend',
      '<meta name="description" content="initial" />'
    );
    await initI18n('ru');
    bindDocumentMetadata();
    applyDocumentMetadata();

    expect(document.title).toContain('DuoVita');
    expect(document.documentElement.lang).toBe('ru');
    expect(document.querySelector('meta[name="description"]')?.getAttribute('content')).toContain(
      'мини-жизнь'
    );

    await i18n.changeLanguage('en');
    expect(document.documentElement.lang).toBe('en');
    expect(document.title).toContain('DuoVita');
    expect(document.querySelector('meta[name="description"]')?.getAttribute('content')).toContain(
      'miniature life'
    );
  });
});
