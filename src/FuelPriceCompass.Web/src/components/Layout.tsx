import {
  Anchor,
  AppShell,
  Box,
  Burger,
  Button,
  Container,
  Drawer,
  Group,
  Image,
  Menu,
  NavLink,
  Stack,
  Text,
} from '@mantine/core';
import { useDisclosure } from '@mantine/hooks';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, Outlet, useLocation } from 'react-router-dom';
import LanguageSwitcher from '@/components/LanguageSwitcher';
import PageMeta from '@/components/PageMeta';
import ScrollToTop from '@/components/ScrollToTop';
import { tokens } from '@/lib/theme';

const navItems = [
  { to: '/', labelKey: 'nav.overview', end: true },
  { to: '/prices', labelKey: 'nav.prices', end: false },
  { to: '/demand', labelKey: 'nav.demand', end: false },
  { to: '/electricity', labelKey: 'nav.electricity', end: false },
  { to: '/ml', labelKey: 'nav.ml', end: false },
];

// Two upstreams now feed the page: the bulletin carries the pump price, excise and VAT, while the
// refined product cost comes from the NYMEX quotes behind the Yahoo Finance chart endpoint.
const sources = [
  {
    url: 'https://energy.ec.europa.eu/data-and-analysis/weekly-oil-bulletin_en',
    labelKey: 'sources.oilBulletin',
  },
  { url: 'https://finance.yahoo.com/quote/RB%3DF', labelKey: 'sources.nymex' },
  { url: 'https://www.alexela.ee/et/elekter', labelKey: 'sources.alexela' },
  { url: 'https://dashboard.elering.ee/et/nps/price', labelKey: 'sources.elering' },
  {
    url: 'https://emta.ee/ariklient/maksud-ja-tasumine/aktsiisid/vedelkutuse-kaitlemine-ja-andmekogud/kutuse-kaitlemine-kks',
    labelKey: 'sources.emta',
  },
];

export default function Layout() {
  const { t } = useTranslation();
  const { pathname } = useLocation();
  const [opened, { toggle, close }] = useDisclosure(false);
  const isActive = (to: string, end: boolean) => (end ? pathname === to : pathname.startsWith(to));

  // A navigation always closes the mobile drawer.
  useEffect(() => close(), [pathname, close]);

  return (
    <>
      <PageMeta />
      <ScrollToTop />
      <AppShell header={{ height: tokens.size.headerHeight }} padding="md" withBorder={false}>
        <AppShell.Header
          style={{
            // Header background and shadow come from the theme (shadows.header).
            background: 'var(--mantine-color-white)',
            boxShadow: 'var(--mantine-shadow-header)',
          }}
        >
          <Container size="lg" h="100%">
            {/* Equal outer columns keep the menu in the exact middle of the header, whatever the logo width. */}
            <Box
              h="100%"
              style={{
                display: 'grid',
                gridTemplateColumns: 'minmax(0, 1fr) auto minmax(0, 1fr)',
                alignItems: 'center',
              }}
            >
              {/* gridColumn is explicit: a hidden middle column would otherwise move the right group
                  into the middle cell on phones. */}
              <Link
                to="/"
                style={{
                  textDecoration: 'none',
                  color: 'inherit',
                  justifySelf: 'start',
                  gridColumn: 1,
                }}
              >
                <Stack gap="xxs" align="flex-start">
                  {/* Alexela wordmark, downloaded from alexela.ee (/themes/public/img/logo-alexela.svg). */}
                  <Image
                    src={`${import.meta.env.BASE_URL}alexela-logo.svg`}
                    alt="Alexela"
                    h={tokens.size.logo}
                    w="auto"
                    fit="contain"
                  />
                  <Text
                    fz="micro"
                    fw={700}
                    c="navy.6"
                    lh="snug"
                    tt="uppercase"
                    style={{ letterSpacing: tokens.tracking.label }}
                  >
                    {t('app.brand')}
                  </Text>
                </Stack>
              </Link>

              {/* Top-level tabs use the same navy underline as the alexela.ee main menu. */}
              <Group h="100%" gap="lg" visibleFrom="sm" justify="center" style={{ gridColumn: 2 }}>
                {navItems.map((item) => (
                  <Anchor
                    key={item.to}
                    component={Link}
                    to={item.to}
                    h="100%"
                    fz="sm"
                    fw={600}
                    underline="never"
                    c={isActive(item.to, item.end) ? 'navy.6' : 'gray.7'}
                    style={{
                      display: 'flex',
                      alignItems: 'center',
                      borderBottom: `${tokens.size.underline}px solid ${
                        isActive(item.to, item.end) ? 'var(--mantine-color-navy-6)' : 'transparent'
                      }`,
                    }}
                  >
                    {t(item.labelKey)}
                  </Anchor>
                ))}
              </Group>

              <Group h="100%" gap="md" justify="flex-end" wrap="nowrap" style={{ gridColumn: 3 }}>
                <Box visibleFrom="md">
                  <LanguageSwitcher />
                </Box>

                <Box visibleFrom="md">
                  <Menu position="bottom-end" shadow="md" width={tokens.size.menu}>
                    <Menu.Target>
                      <Button variant="subtle" color="navy" size="compact-sm" fz="sm" fw={600}>
                        {t('header.source')}
                      </Button>
                    </Menu.Target>
                    <Menu.Dropdown>
                      {sources.map((source) => (
                        <Menu.Item
                          key={source.url}
                          component="a"
                          href={source.url}
                          target="_blank"
                          rel="noreferrer"
                        >
                          {t(source.labelKey)}
                        </Menu.Item>
                      ))}
                    </Menu.Dropdown>
                  </Menu>
                </Box>

                <Burger
                  opened={opened}
                  onClick={toggle}
                  hiddenFrom="sm"
                  size="sm"
                  color="navy"
                  aria-label={opened ? t('header.closeMenu') : t('header.openMenu')}
                />
              </Group>
            </Box>
          </Container>
        </AppShell.Header>

        <AppShell.Main>
          {/* On phones the side gap is the AppShell padding only, the same as the gap above the content. */}
          <Container size="lg" px={{ base: 0, sm: 'md' }}>
            <Outlet />
          </Container>
        </AppShell.Main>
      </AppShell>

      {/* Mobile menu: the same destinations as the header tabs, opened by the burger. */}
      <Drawer
        opened={opened}
        onClose={close}
        position="right"
        size={tokens.size.drawer}
        padding="md"
        hiddenFrom="sm"
        title={<Text fw={700}>{t('header.menu')}</Text>}
        zIndex={300}
      >
        <Stack gap="xxs">
          {navItems.map((item) => (
            <NavLink
              key={item.to}
              component={Link}
              to={item.to}
              label={t(item.labelKey)}
              active={isActive(item.to, item.end)}
              color="navy"
              variant="light"
              onClick={close}
            />
          ))}
          <Group justify="center" mt="md">
            <LanguageSwitcher />
          </Group>
          <Group gap="xxs" justify="center" mt="md">
            <Text size="xs" c="dimmed">
              {t('header.source')}:
            </Text>
            {sources.map((source) => (
              <Anchor
                key={source.url}
                href={source.url}
                target="_blank"
                rel="noreferrer"
                size="xs"
                c="dimmed"
              >
                {t(source.labelKey)}
              </Anchor>
            ))}
          </Group>
        </Stack>
      </Drawer>

      {/* The footer scrolls with the page, like on alexela.ee, so it never covers the chart. */}
      <Box component="footer" py="md" style={{ background: 'var(--mantine-color-gray-0)' }}>
        <Container size="lg">
          <Text size="xs" c="dimmed">
            {t('footer.note')}
          </Text>
        </Container>
      </Box>
    </>
  );
}
