import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router-dom';

// Document metadata comes from the translation files, so it follows the reader's language. React 19
// hoists <title>, <meta> and <link> rendered here into <head>; index.html keeps only the static tags.
// Pages with their own title and description; any other route uses the site-wide text in `app.*`.
const pageKeys: Record<string, string> = {
  '/prices': 'meta.prices',
  '/demand': 'meta.demand',
  '/electricity': 'meta.electricity',
  '/ml': 'meta.ml',
};

export default function PageMeta() {
  const { t } = useTranslation();
  const { pathname } = useLocation();
  const key = pageKeys[pathname];
  const title = key ? t(`${key}.title`) : t('app.title');
  const description = key ? t(`${key}.description`) : t('app.description');
  const url = `${window.location.origin}${pathname}`;
  const image = `${window.location.origin}/icon-192.png`;

  return (
    <>
      <title>{title}</title>
      <meta name="description" content={description} />
      <meta name="application-name" content={t('app.brand')} />
      <link rel="canonical" href={url} />
      <meta property="og:type" content="website" />
      <meta property="og:site_name" content={t('app.brand')} />
      <meta property="og:title" content={title} />
      <meta property="og:description" content={description} />
      <meta property="og:url" content={url} />
      <meta property="og:locale" content={t('app.locale')} />
      <meta property="og:image" content={image} />
      <meta name="twitter:card" content="summary" />
    </>
  );
}
