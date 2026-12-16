import { Button, Group, Text } from '@mantine/core';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api } from '@/api/client';
import type { FuelProduct } from '@/api/types';

type State = 'idle' | 'sending' | 'sent' | 'failed';

// "Was this useful?" under the fill-up advice. Sends only the product, the advice and the yes/no answer.
export default function AdviceFeedback({
  product,
  action,
}: {
  product: FuelProduct;
  action: 'wait' | 'fill-now';
}) {
  const { t } = useTranslation();
  const [state, setState] = useState<State>('idle');

  async function send(helpful: boolean) {
    setState('sending');
    try {
      await api.feedback({ product, action, helpful });
      setState('sent');
    } catch {
      setState('failed');
    }
  }

  if (state === 'sent') {
    return (
      <Text size="xs" c="dimmed" role="status">
        {t('feedback.thanks')}
      </Text>
    );
  }

  return (
    <Group gap="xs" align="center" wrap="wrap">
      <Text size="xs" c="dimmed">
        {t('feedback.question')}
      </Text>
      <Button
        size="compact-xs"
        variant="light"
        color="navy"
        disabled={state === 'sending'}
        onClick={() => void send(true)}
      >
        {t('feedback.helpful')}
      </Button>
      <Button
        size="compact-xs"
        variant="subtle"
        color="gray"
        disabled={state === 'sending'}
        onClick={() => void send(false)}
      >
        {t('feedback.notHelpful')}
      </Button>
      {state === 'failed' && (
        <Text size="xs" c="danger.6" role="alert">
          {t('feedback.failed')}
        </Text>
      )}
    </Group>
  );
}
