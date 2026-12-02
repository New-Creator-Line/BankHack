<script setup lang="ts">
import { computed } from 'vue'
import { useNav } from '@slidev/client'

interface Props {
  name: string
  initials: string
  role: string
  highlight: string
  telegramHandle: string
  qrSrc: string
  photo?: string
  compact?: boolean
  phaseDelay?: string
  floatDuration?: string
  variant?: 0 | 1 | 2 | 3
}

const props = withDefaults(defineProps<Props>(), {
  photo: undefined,
  compact: false,
  phaseDelay: undefined,
  floatDuration: undefined,
  variant: 0,
})

const { isPrintMode } = useNav()

const variantClass = computed(() => `team-float--v${props.variant}`)

const floatStyle = computed(() => {
  if (isPrintMode.value) return {}
  const style: Record<string, string> = {}
  if (props.floatDuration) style.animationDuration = props.floatDuration
  if (props.phaseDelay) style.animationDelay = props.phaseDelay
  return style
})
</script>

<template>
  <div class="team-card-shell h-full w-full">
    <div
      class="team-float-inner"
      :class="[variantClass, { 'team-print-freeze': isPrintMode }]"
      :style="floatStyle"
    >
      <article class="team-card" :class="{ 'team-card--compact': compact }" tabindex="0">
        <!-- Subtle Malachite Border Beam -->
        <div v-if="!isPrintMode" class="team-border-beam" aria-hidden="true" />
        <!-- Specular Diagonal Glass Sheen -->
        <div v-if="!isPrintMode" class="team-glass-sheen" aria-hidden="true" />

        <template v-if="compact">
          <!-- Compact 2x2 Horizontal Layout -->
          <div class="compact-head">
            <div class="team-avatar-wrap">
              <img
                v-if="photo"
                :src="photo"
                :alt="name"
                class="team-avatar-img"
              />
              <div v-else class="team-monogram" aria-hidden="true">
                <span>{{ initials }}</span>
              </div>
            </div>
            <div class="compact-identity">
              <h3 class="team-name compact-name">{{ name }}</h3>
              <span class="team-role-badge">{{ role }}</span>
            </div>
          </div>

          <div class="compact-body">
            <div class="compact-info">
              <p class="team-highlight compact-highlight">
                {{ highlight }}
              </p>
              <div class="team-tg-pill">
                <svg
                  class="team-tg-icon"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                  aria-hidden="true"
                >
                  <path d="M22 2L11 13" />
                  <path d="M22 2L15 22L11 13L2 9L22 2Z" />
                </svg>
                <span class="team-tg-handle">{{ telegramHandle }}</span>
              </div>
            </div>

            <div class="team-qr-box compact-qr-box">
              <img
                :src="qrSrc"
                :alt="`Telegram QR ${telegramHandle}`"
                class="team-qr-img"
              />
            </div>
          </div>
        </template>

        <template v-else>
          <!-- Header: Avatar / Monogram + Name + Role Badge -->
          <div class="team-card-head">
            <div class="team-avatar-wrap">
              <img
                v-if="photo"
                :src="photo"
                :alt="name"
                class="team-avatar-img"
              />
              <div v-else class="team-monogram" aria-hidden="true">
                <span>{{ initials }}</span>
              </div>
            </div>
            <h3 class="team-name">{{ name }}</h3>
            <span class="team-role-badge">{{ role }}</span>
          </div>

          <!-- Concise 2-3 Line Highlight -->
          <p class="team-highlight">
            {{ highlight }}
          </p>

          <!-- Telegram Handle & Crisp Scannable QR Code -->
          <div class="team-qr-footer">
            <div class="team-tg-pill">
              <svg
                class="team-tg-icon"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linecap="round"
                stroke-linejoin="round"
                aria-hidden="true"
              >
                <path d="M22 2L11 13" />
                <path d="M22 2L15 22L11 13L2 9L22 2Z" />
              </svg>
              <span class="team-tg-handle">{{ telegramHandle }}</span>
            </div>
            <div class="team-qr-box">
              <img
                :src="qrSrc"
                :alt="`Telegram QR ${telegramHandle}`"
                class="team-qr-img"
              />
            </div>
          </div>
        </template>
      </article>
    </div>
  </div>
</template>

<style scoped>
/* Elevate hovered/focused <v-drag> outer zone above siblings */
:global([data-drag-id]:has(.team-card:hover)),
:global([data-drag-id]:has(.team-card:focus-within)) {
  z-index: 200 !important;
}

.team-card-shell {
  position: relative;
}

.team-float-inner {
  width: 100%;
  height: 100%;
  will-change: transform;
  transform-origin: 50% 50%;
}

/* Pause float on hover/focus so QR code is steady for scanning */
.team-float-inner:hover,
.team-float-inner:focus-within {
  animation-play-state: paused;
}

/* 4 Organic Desynchronized Orbits (bounded within ±3.5px X, ±9px Y, ±0.6deg) */
.team-float--v0 {
  animation: float-v0 7.2s cubic-bezier(0.45, 0.05, 0.55, 0.95) 0s infinite;
}
.team-float--v1 {
  animation: float-v1 8.3s cubic-bezier(0.45, 0.05, 0.55, 0.95) -2.4s infinite;
}
.team-float--v2 {
  animation: float-v2 7.7s cubic-bezier(0.45, 0.05, 0.55, 0.95) -4.9s infinite;
}
.team-float--v3 {
  animation: float-v3 8.9s cubic-bezier(0.45, 0.05, 0.55, 0.95) -6.5s infinite;
}

@keyframes float-v0 {
  0%, 100% { transform: translate3d(0px, 0px, 0) rotate(0deg); }
  25%      { transform: translate3d(3px, -7px, 0) rotate(0.5deg); }
  50%      { transform: translate3d(-2px, -3px, 0) rotate(-0.35deg); }
  75%      { transform: translate3d(-3px, 6px, 0) rotate(-0.5deg); }
}

@keyframes float-v1 {
  0%, 100% { transform: translate3d(0px, 0px, 0) rotate(0deg); }
  28%      { transform: translate3d(-3.5px, 7px, 0) rotate(-0.55deg); }
  56%      { transform: translate3d(2.5px, -8px, 0) rotate(0.6deg); }
  82%      { transform: translate3d(3.5px, -2px, 0) rotate(0.3deg); }
}

@keyframes float-v2 {
  0%, 100% { transform: translate3d(0px, 0px, 0) rotate(0deg); }
  30%      { transform: translate3d(2.5px, 8px, 0) rotate(0.45deg); }
  62%      { transform: translate3d(-3px, -6px, 0) rotate(-0.45deg); }
  85%      { transform: translate3d(-1.5px, -2px, 0) rotate(0.2deg); }
}

@keyframes float-v3 {
  0%, 100% { transform: translate3d(0px, 0px, 0) rotate(0deg); }
  24%      { transform: translate3d(-3.5px, -9px, 0) rotate(-0.55deg); }
  54%      { transform: translate3d(3px, 6px, 0) rotate(0.5deg); }
  78%      { transform: translate3d(2px, -4px, 0) rotate(-0.25deg); }
}

/* Card Surface: SBBOL Malachite Frosted Glass */
.team-card {
  position: relative;
  width: 100%;
  height: 100%;
  border-radius: 16px;
  padding: 15px 12px 13px;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: space-between;
  overflow: hidden;
  background: rgba(255, 255, 255, 0.84);
  backdrop-filter: blur(14px);
  -webkit-backdrop-filter: blur(14px);
  border: 1px solid rgba(14, 118, 131, 0.16);
  box-shadow:
    0 4px 18px rgba(0, 94, 127, 0.06),
    0 1px 3px rgba(24, 39, 51, 0.04),
    inset 0 1px 0 rgba(255, 255, 255, 0.88);
  transition:
    transform 280ms cubic-bezier(0.22, 1, 0.36, 1),
    box-shadow 280ms ease,
    border-color 280ms ease;
  outline: none;
}

.team-card:hover,
.team-card:focus-visible {
  transform: translateY(-4px) scale(1.018);
  border-color: rgba(33, 161, 154, 0.48);
  box-shadow:
    0 16px 34px -8px rgba(0, 94, 127, 0.18),
    0 6px 16px -4px rgba(17, 191, 106, 0.12),
    inset 0 1px 0 rgba(255, 255, 255, 0.96);
}

/* Malachite Border Beam (masked to 1.5px border ring) */
.team-border-beam {
  pointer-events: none;
  position: absolute;
  inset: 0;
  border-radius: inherit;
  padding: 1.5px;
  -webkit-mask:
    linear-gradient(#fff 0 0) content-box,
    linear-gradient(#fff 0 0);
  -webkit-mask-composite: xor;
  mask:
    linear-gradient(#fff 0 0) content-box,
    linear-gradient(#fff 0 0);
  mask-composite: exclude;
  opacity: 0.48;
  transition: opacity 260ms ease;
}

.team-card:hover .team-border-beam {
  opacity: 0.95;
}

.team-border-beam::after {
  content: '';
  position: absolute;
  width: 110px;
  aspect-ratio: 1;
  background: linear-gradient(to left, #11bf6a, #21a19a, #005e7f, transparent);
  offset-anchor: 90% 50%;
  offset-path: rect(0 auto auto 0 round 16px);
  animation: team-beam-orbit 9s linear infinite;
}

.team-float--v1 .team-border-beam::after { animation-delay: -2.2s; }
.team-float--v2 .team-border-beam::after { animation-delay: -4.5s; }
.team-float--v3 .team-border-beam::after { animation-delay: -6.8s; }

@keyframes team-beam-orbit {
  to { offset-distance: 100%; }
}

/* Subtle Diagonal Glass Sheen */
.team-glass-sheen {
  pointer-events: none;
  position: absolute;
  inset: -40% -80%;
  background: linear-gradient(
    115deg,
    transparent 42%,
    rgba(255, 255, 255, 0.55) 49%,
    rgba(33, 161, 154, 0.1) 52%,
    transparent 58%
  );
  transform: translateX(-60%);
  animation: team-sheen-sweep 10s ease-in-out infinite;
}

.team-float--v1 .team-glass-sheen { animation-delay: -2.7s; }
.team-float--v2 .team-glass-sheen { animation-delay: -5.3s; }
.team-float--v3 .team-glass-sheen { animation-delay: -7.9s; }

@keyframes team-sheen-sweep {
  0%, 72%   { transform: translateX(-60%); opacity: 0; }
  80%       { opacity: 1; }
  94%, 100% { transform: translateX(65%); opacity: 0; }
}

/* Avatar / Monogram Frame */
.team-card-head {
  display: flex;
  flex-direction: column;
  align-items: center;
  text-align: center;
  gap: 5px;
  width: 100%;
}

.team-avatar-wrap {
  position: relative;
  width: 60px;
  height: 60px;
  border-radius: 18px;
  padding: 2px;
  background: linear-gradient(135deg, #005e7f 0%, #0e7683 55%, #21a19a 100%);
  box-shadow: 0 6px 14px -4px rgba(0, 94, 127, 0.28);
}

.team-avatar-wrap::before {
  content: '';
  position: absolute;
  inset: -5px;
  border-radius: 22px;
  background: conic-gradient(from 195deg at 50% 50%, #005e7f, #0e7683, #21a19a, #11bf6a, #005e7f);
  filter: blur(10px);
  opacity: 0.24;
  z-index: -1;
  transition: opacity 280ms ease;
}

.team-card:hover .team-avatar-wrap::before {
  opacity: 0.5;
}

.team-avatar-img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  object-position: top center;
  border-radius: 16px;
  background: #f5f8fc;
}

.team-monogram {
  width: 100%;
  height: 100%;
  border-radius: 16px;
  background: linear-gradient(145deg, #004e68 0%, #0e7683 62%, #21a19a 100%);
  display: flex;
  align-items: center;
  justify-content: center;
  font-family: var(--font-display, 'SBSansDisplay', sans-serif);
  font-size: 23px;
  font-weight: 700;
  color: #ffffff;
  letter-spacing: -0.02em;
  box-shadow: inset 0 1px 1px rgba(255, 255, 255, 0.35);
}

.team-name {
  margin: 4px 0 0;
  font-family: var(--font-display, 'SBSansDisplay', sans-serif);
  font-size: 16px;
  font-weight: 700;
  line-height: 1.18;
  color: var(--text-primary, #1f1f22);
}

.team-role-badge {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  padding: 3px 10px;
  border-radius: 999px;
  font-size: 10px;
  font-weight: 600;
  line-height: 1.2;
  white-space: nowrap;
  color: #0e7683;
  background: rgba(14, 118, 131, 0.1);
  border: 1px solid rgba(14, 118, 131, 0.2);
}

/* Concise Highlight */
.team-highlight {
  margin: 0;
  padding: 0 2px;
  font-size: 11px;
  font-weight: 500;
  line-height: 1.38;
  text-align: center;
  color: var(--text-secondary, #4a5058);
  display: -webkit-box;
  -webkit-line-clamp: 3;
  -webkit-box-orient: vertical;
  overflow: hidden;
}

/* Telegram Handle + Scannable QR Footer */
.team-qr-footer {
  width: 100%;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 7px;
}

.team-tg-pill {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  padding: 3px 10px;
  border-radius: 999px;
  background: rgba(245, 248, 252, 0.92);
  border: 1px solid rgba(14, 118, 131, 0.16);
  max-width: 100%;
}

.team-tg-icon {
  width: 11px;
  height: 11px;
  color: #0e7683;
  flex-shrink: 0;
}

.team-tg-handle {
  font-size: 11px;
  font-weight: 600;
  color: #005e7f;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.team-qr-box {
  width: 108px;
  height: 108px;
  padding: 5px;
  border-radius: 12px;
  background: #ffffff;
  border: 1px solid #dbe8ec;
  box-shadow: 0 2px 8px rgba(0, 94, 127, 0.06);
  flex-shrink: 0;
}

.team-qr-img {
  width: 100%;
  height: 100%;
  display: block;
}

/* Compact 2x2 Horizontal Mode (296x242) */
.team-card--compact {
  padding: 15px 15px 14px;
  align-items: stretch;
  justify-content: space-between;
}

.compact-head {
  display: flex;
  align-items: center;
  gap: 12px;
  width: 100%;
}

.compact-identity {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 5px;
  min-width: 0;
  flex: 1;
}

.compact-name {
  margin: 0;
  font-size: 18px;
  line-height: 1.15;
}

.compact-body {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 10px;
  width: 100%;
  flex: 1;
  margin-top: 10px;
}

.compact-info {
  display: flex;
  flex-direction: column;
  justify-content: space-between;
  align-items: flex-start;
  height: 100%;
  flex: 1;
  min-width: 0;
  gap: 8px;
}

.compact-highlight {
  padding: 0;
  text-align: left;
  font-size: 11.5px;
  line-height: 1.38;
  -webkit-line-clamp: 4;
}

.compact-qr-box {
  width: 80px;
  height: 80px;
  padding: 4px;
  border-radius: 10px;
}

/* Print & Reduced-Motion Freeze */
.team-print-freeze,
.team-print-freeze .team-card {
  animation: none !important;
  transform: none !important;
  transition: none !important;
}

@media print, (prefers-reduced-motion: reduce) {
  .team-float-inner,
  .team-border-beam::after,
  .team-glass-sheen {
    animation: none !important;
    transform: none !important;
  }
  .team-glass-sheen,
  .team-border-beam {
    display: none !important;
  }
}
</style>
