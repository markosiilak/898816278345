import { Box, Card as MantineCard, Group, Stack, Text, Title } from '@mantine/core';
import type { CardProps as MantineCardProps } from '@mantine/core';
import type { ReactNode } from 'react';

// Mantine's own props are forwarded, so a caller can say mb="sm" or w="100%" without this wrapper
// growing a prop of its own for every spacing decision.
interface CardProps extends Omit<MantineCardProps, 'children'> {
  title?: string;
  description?: string;
  action?: ReactNode;
  children: ReactNode;
}

export default function Card({ title, description, action, className, style, children, ...rest }: CardProps) {
  return (
    <MantineCard
      radius="lg"
      p="lg"
      className={className}
      style={{ borderColor: 'var(--mantine-color-gray-2)', ...style }}
      {...rest}
    >
      {(title || action) && (
        <Group justify="space-between" align="flex-start" gap="md" mb="md" wrap="nowrap">
          <Stack gap="xxs" miw={0} style={{ flex: 1 }}>
            {title && (
              <Title order={2} size="h4">
                {title}
              </Title>
            )}
            {description && (
              <Text size="sm" c="dimmed">
                {description}
              </Text>
            )}
          </Stack>
          {action && <Box style={{ flexShrink: 0 }}>{action}</Box>}
        </Group>
      )}
      {children}
    </MantineCard>
  );
}
