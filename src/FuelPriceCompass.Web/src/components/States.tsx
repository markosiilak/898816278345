import { Alert, Box, Button, Card, LoadingOverlay, Text } from '@mantine/core';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { tokens } from '@/lib/theme';

interface LoadingAreaProps {
  visible: boolean;
  children: ReactNode;
  /** Keeps the card height stable while the first request is in flight. */
  minHeight?: number;
}

// Every block whose data comes from the API is wrapped in this, so loading looks the same
// everywhere: the existing content stays in place and Mantine's overlay dims it.
export function LoadingArea({
  visible,
  children,
  minHeight = tokens.size.loading.default,
}: LoadingAreaProps) {
  return (
    <Box pos="relative" mih={minHeight}>
      <LoadingOverlay
        visible={visible}
        zIndex={5}
        overlayProps={{ backgroundOpacity: 0.45, blur: 2 }}
        loaderProps={{ color: 'navy', size: 'sm' }}
      />
      {children}
    </Box>
  );
}

interface ErrorStateProps {
  message: string;
  onRetry?: () => void;
}

export function ErrorState({ message, onRetry }: ErrorStateProps) {
  const { t } = useTranslation();
  return (
    <Alert color="danger" variant="light" radius="lg" title={t('states.loadFailed')}>
      <Text size="sm">{message}</Text>
      {onRetry && (
        <Button mt="sm" size="xs" color="danger" variant="light" onClick={onRetry}>
          {t('states.retry')}
        </Button>
      )}
    </Alert>
  );
}

export function EmptyState({ message }: { message: string }) {
  return (
    <Card radius="lg" p="lg" style={{ borderStyle: 'dashed' }}>
      <Text size="sm" c="dimmed">
        {message}
      </Text>
    </Card>
  );
}
