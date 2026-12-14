import { Button, Card, Center, Stack, Text, Title } from '@mantine/core';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router-dom';
import { tokens } from '@/lib/theme';

export default function NotFoundPage() {
  const { t } = useTranslation();
  return (
    <Center mih={tokens.size.notFound}>
      <Card withBorder radius="lg" p="xl">
        <Stack align="center" gap="xs">
          <Text size="sm" fw={600} tt="uppercase" c="navy.6" style={{ letterSpacing: tokens.tracking.wide }}>
            404
          </Text>
          <Title order={1} fz="title">
            {t('notFound.title')}
          </Title>
          <Text size="sm" c="dimmed" ta="center">
            {t('notFound.text')}
          </Text>
          <Button component={Link} to="/" mt="md" color="brand">
            {t('notFound.cta')}
          </Button>
        </Stack>
      </Card>
    </Center>
  );
}
