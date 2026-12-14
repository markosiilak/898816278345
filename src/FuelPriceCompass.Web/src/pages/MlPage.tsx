import {
  Alert,
  Anchor,
  Button,
  Chip,
  Group,
  SegmentedControl,
  Stack,
  Text,
  TextInput,
  Title,
} from '@mantine/core';
import { useMemo, useRef, useState } from 'react';
import type { FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router-dom';
import type { AskResponse, FuelProduct } from '@/api/types';
import { ApiStatusError, api } from '@/api/client';
import { useDemandForecast, useForecast, useRecommendation } from '@/api/queries';
import Card from '@/components/Card';
import { LoadingArea } from '@/components/States';
import { SUPPORTED_LANGUAGES, currentLanguage } from '@/lib/i18n';
import { products } from '@/lib/format';
import { INTENTS, buildAnswer, detectIntent, detectProduct } from '@/lib/modelQa';
import type { Intent, Keywords } from '@/lib/modelQa';
import { tokens } from '@/lib/theme';

const PRODUCT_KEYS: FuelProduct[] = ['Euro95', 'Diesel', 'HeatingOil', 'Lpg'];

// A question answered by the page's own rules (a chip or a keyword match), or by the language model.
type Question =
  | { kind: 'rules'; intent: Intent; product: FuelProduct; text: string }
  | { kind: 'ai'; product: FuelProduct; text: string; answer: string };

export default function MlPage() {
  const { t, i18n } = useTranslation();
  const [text, setText] = useState('');
  const [product, setProduct] = useState<FuelProduct>('Diesel');
  const [asked, setAsked] = useState<Question | null>(null);
  const [notUnderstood, setNotUnderstood] = useState(false);
  const [thinking, setThinking] = useState(false);
  const [failed, setFailed] = useState(false);
  const [limited, setLimited] = useState(false);
  // Only the newest question may show its answer: an older, slower reply must not overwrite it.
  const latest = useRef(0);

  // Keywords of all three languages are tried, so a question matches whichever language it is written in.
  const keywords = useMemo(() => {
    const words = (key: string, lng: string) =>
      String(i18n.t(key, { lng, defaultValue: '' }))
        .split(',')
        .map((word) => word.trim())
        .filter(Boolean);
    const intents = {} as Keywords<Intent>;
    for (const intent of INTENTS) {
      intents[intent] = SUPPORTED_LANGUAGES.flatMap((lng) => words(`ml.keywords.${intent}`, lng));
    }
    const productWords = {} as Keywords<FuelProduct>;
    for (const key of PRODUCT_KEYS) {
      productWords[key] = SUPPORTED_LANGUAGES.flatMap((lng) => words(`ml.productKeywords.${key}`, lng));
    }
    return { intents, productWords };
  }, [i18n]);

  const askRules = (query: string, forced?: Intent): boolean => {
    latest.current += 1;
    const intent = forced ?? detectIntent(query, keywords.intents);
    if (!intent) return false;
    const named = detectProduct(query, keywords.productWords);
    if (named) setProduct(named);
    setNotUnderstood(false);
    setAsked({ kind: 'rules', intent, product: named ?? product, text: query });
    return true;
  };

  // A typed question goes to the language model on the server. When that is off or fails, the keyword
  // rules answer instead, so the page works without a key.
  const askModel = async (query: string, forProduct: FuelProduct) => {
    const id = ++latest.current;
    // The old answer is cleared first, so a new question never sits above the previous answer.
    setAsked(null);
    setNotUnderstood(false);
    setThinking(true);
    setFailed(false);
    setLimited(false);
    let reply: AskResponse | undefined;
    let error: unknown;
    try {
      reply = await api.ask({ question: query, product: forProduct, language: currentLanguage() });
    } catch (caught) {
      error = caught;
    }
    if (id !== latest.current) return;
    setThinking(false);

    if (reply?.source === 'gemini' && reply.answer) {
      setAsked({ kind: 'ai', product: forProduct, text: query, answer: reply.answer });
      return;
    }
    const tooMany = error instanceof ApiStatusError && error.status === 429;
    setLimited(tooMany);
    setFailed(Boolean(error) && !tooMany);
    if (!askRules(query)) {
      // The limit message already explains why there is no answer; do not add "not understood" to it.
      setAsked(null);
      setNotUnderstood(!tooMany);
    }
  };

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    const query = text.trim();
    if (!query) return;
    void askModel(query, detectProduct(query, keywords.productWords) ?? product);
  };

  // The segmented control re-answers the same question for another product.
  const changeProduct = (value: string) => {
    const next = value as FuelProduct;
    setProduct(next);
    if (asked?.kind === 'rules') setAsked({ ...asked, product: next });
    else if (asked?.kind === 'ai') void askModel(asked.text, next);
  };

  const active = asked?.product ?? product;
  const forecast = useForecast(active);
  const recommendation = useRecommendation(active);
  const demandProduct = active === 'Diesel' ? 'Diesel' : 'Euro95';
  const demand = useDemandForecast(demandProduct);
  const hasDemand = active === 'Diesel' || active === 'Euro95';

  const rules = asked?.kind === 'rules' ? asked : null;
  const answer = rules
    ? buildAnswer({
        intent: rules.intent,
        product: active,
        productLabel: t(`products.${active}`),
        forecast: forecast.data,
        recommendation: recommendation.data,
        demand: hasDemand ? demand.data : undefined,
      })
    : null;
  const loading =
    thinking ||
    (rules !== null &&
      ((rules.intent === 'signal' && recommendation.isPending) ||
        (rules.intent === 'demand' && hasDemand && demand.isPending) ||
        (['why', 'accuracy', 'windows', 'forecast'].includes(rules.intent) && forecast.isPending)));

  const link = rules?.intent === 'demand' ? '/demand' : '/prices';

  return (
    <Stack gap="sm">
      <div>
        <Title order={1} fz={{ base: 'title', sm: 'stat' }}>
          {t('ml.title')}
        </Title>
        <Text mt="xxs" size="sm" c="dimmed">
          {t('ml.subtitle')}
        </Text>
      </div>

      <Card title={t('ml.askTitle')} description={t('ml.askDesc')}>
        <Stack gap="sm">
          <form onSubmit={onSubmit} role="search">
            <Group gap="xs" align="flex-end" wrap="nowrap">
              <TextInput
                flex={1}
                aria-label={t('ml.askTitle')}
                placeholder={t('ml.placeholder')}
                value={text}
                onChange={(event) => setText(event.currentTarget.value)}
                maxLength={200}
              />
              <Button type="submit" color="brand" disabled={!text.trim()}>
                {t('ml.ask')}
              </Button>
            </Group>
          </form>
          <Text size="xs" c="dimmed">
            {t('ml.privacyHint')}
          </Text>

          <SegmentedControl
            size="xs"
            value={active}
            onChange={changeProduct}
            data={products.map((p) => ({ value: p.value, label: t(p.labelKey) }))}
            aria-label={t('ml.product')}
          />

          <Group gap="xs">
            {INTENTS.map((intent) => (
              <Chip
                key={intent}
                checked={rules?.intent === intent}
                onChange={() => {
                  // A second click on the chosen question switches it off again.
                  if (rules?.intent === intent) {
                    setAsked(null);
                    setText('');
                    setNotUnderstood(false);
                    return;
                  }
                  const question = t(`ml.suggestions.${intent}`);
                  setText(question);
                  askRules(question, intent);
                }}
                variant="light"
                color="navy"
              >
                {t(`ml.suggestions.${intent}`)}
              </Chip>
            ))}
          </Group>
        </Stack>
      </Card>

      {notUnderstood && (
        <Alert color="gray" role="status">
          {failed ? t('ml.modelFailed') : t('ml.notUnderstood')}
        </Alert>
      )}

      {limited && (
        <Alert color="gray" role="status">
          {t('ml.rateLimited')}
        </Alert>
      )}

      {(asked || thinking) && (
        <Card title={asked?.text ?? text}>
          <LoadingArea visible={loading} minHeight={tokens.size.loading.status}>
            {asked?.kind === 'ai' && (
              <Stack gap="xs" role="status" aria-live="polite">
                <Text style={{ whiteSpace: 'pre-line' }}>{asked.answer}</Text>
                <Text size="xs" c="dimmed">
                  {t('ml.basisAi')}
                </Text>
              </Stack>
            )}
            {answer && (
              <Stack gap="xs" role="status" aria-live="polite">
                <Text>{t(`ml.answers.${answer.key}`, answer.params)}</Text>
                <Group gap="md">
                  <Anchor component={Link} to={link} size="sm">
                    {t('ml.openPage')}
                  </Anchor>
                </Group>
                <Text size="xs" c="dimmed">
                  {t('ml.basis')}
                </Text>
              </Stack>
            )}
          </LoadingArea>
        </Card>
      )}
    </Stack>
  );
}
