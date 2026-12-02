<script setup lang="ts">
import AppleBentoGrid from './AppleBentoGrid.vue'
</script>

<template>
  <AppleBentoGrid theme="light" :columns="12" rows="repeat(4, minmax(0, 1fr))" :gap="10" :padding="4" :animate="true">
    <!-- 1. Row 1, Cols 1-2: Speed KPI -->
    <div
      class="bento-tile bento-tile--soft-green col-span-2 row-span-1"
      style="grid-column: 1 / 3; grid-row: 1 / 2;"
    >
      <div class="flex items-center justify-between gap-1">
        <span class="bento-eyebrow text-[#0E7683]">До 30×</span>
        <span class="text-[9.5px] font-semibold text-[#596068] line-through">5 минут</span>
      </div>
      <div class="bento-kpi bento-grad-text bento-grad-sber text-[28px] whitespace-nowrap">~10 сек</div>
      <div class="bento-label text-[10px]">Сборка и проверка</div>
    </div>

    <!-- 2. Row 1, Cols 3-4: OCR Tile -->
    <div
      class="bento-tile col-span-2 row-span-1"
      style="grid-column: 3 / 5; grid-row: 1 / 2;"
    >
      <div class="flex items-center justify-between gap-1">
        <span class="bento-title-sm text-[11.5px] leading-tight">OCR счетов<br />и накладных</span>
      </div>
      <div class="flex-1 min-h-0 flex items-end justify-center pt-1 overflow-hidden">
        <img
          src="/assets/bento/el_ocr_badge_bento.png"
          alt="OCR счетов и накладных"
          class="max-h-[56px] w-auto object-contain"
        />
      </div>
    </div>

    <!-- 3. Row 2, Cols 1-4: What-If Sliders -->
    <div
      class="bento-tile col-span-4 row-span-1"
      style="grid-column: 1 / 5; grid-row: 2 / 3;"
    >
      <div class="flex items-center justify-between gap-2 h-full">
        <div class="flex flex-col justify-between h-full shrink-0">
          <span class="bento-eyebrow text-[#0E7683]">What-If Сценарии</span>
          <div class="bento-title-sm text-[13px] leading-snug">Прогноз<br />кассовых разрывов</div>
          <span class="bento-label text-[9.5px]">УСН 6% и остатки BYN</span>
        </div>
        <div class="flex-1 min-w-0 h-full flex items-center justify-end overflow-hidden">
          <img
            src="/assets/bento/el_sliders_alpha.png"
            alt="What-If слайдеры прогноза"
            class="max-h-[94px] w-auto object-contain"
          />
        </div>
      </div>
    </div>

    <!-- 4. Row 1-2, Cols 5-8: Center Hero -->
    <div
      class="bento-tile bento-tile--center col-span-4 row-span-2 !pb-0 !pt-3.5 !px-3"
      style="grid-column: 5 / 9; grid-row: 1 / 3; background: linear-gradient(180deg, #FFFFFF 0%, #EAF4F6 100%); border-color: rgba(14, 118, 131, 0.24);"
    >
      <div class="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-white text-[10.5px] font-bold shadow-sm shrink-0" style="background: var(--bento-grad-sber);">
        <svg class="w-3 h-3 shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3l1.9 5.8H20l-4.9 3.6 1.9 5.8L12 14.6l-5 3.6 1.9-5.8L4 8.8h6.1z" /></svg>
        <span>СберБизнес AI</span>
      </div>
      <div class="text-[11.5px] font-bold text-[#1F1F22] mt-1.5 shrink-0">Единый диалог для ИП и ЮЛ</div>
      <div class="flex-1 min-h-0 w-full flex items-end justify-center mt-2 overflow-hidden">
        <img
          src="/assets/bento/ui_02_ai_sliders_fade.png"
          alt="СберБизнес AI интерфейс"
          class="h-full max-h-[180px] w-auto object-contain object-top drop-shadow-md"
        />
      </div>
    </div>

    <!-- 5. Row 1-2, Cols 9-12: On-Premise AI Chip Tile -->
    <div
      class="bento-tile bento-tile--center col-span-4 row-span-2"
      style="grid-column: 9 / 13; grid-row: 1 / 3; background: #FFFFFF; border-color: #DBE8EC;"
    >
      <div class="bento-chip-wrap my-1">
        <div class="bento-chip-core px-5 py-3.5 text-center">
          <span class="text-[9.5px] font-bold uppercase tracking-widest text-[#21A19A]">On-Premise GPU</span>
          <span class="text-[14.5px] font-extrabold tracking-tight text-white mt-0.5 leading-tight">Qwen3 4B +<br />Ministral 3B</span>
        </div>
      </div>
      <div class="mt-3 flex flex-col items-center gap-1">
        <div class="text-[12px] font-extrabold text-[#1F1F22]">100% On-Premise GPU</div>
        <div class="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full bg-[#E6F5EE] text-[#0B7A43] text-[9.5px] font-bold">
          <svg class="w-2.5 h-2.5 shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="11" width="18" height="11" rx="2" ry="2"/><path d="M7 11V7a5 5 0 0 1 10 0v4"/></svg>
          <span>Zero Cloud Leak</span>
        </div>
      </div>
    </div>

    <!-- 6. Row 3-4, Cols 1-3: Zero-PII & OTP -->
    <div
      class="bento-tile col-span-3 row-span-2 !pb-0"
      style="grid-column: 1 / 4; grid-row: 3 / 5;"
    >
      <div class="shrink-0">
        <span class="bento-eyebrow text-[#0E7683]">Zero-PII + Подпись</span>
        <div class="bento-title-sm mt-0.5">Маскировка 99-З + OTP</div>
      </div>
      <div class="flex-1 min-h-0 flex items-end justify-center mt-2 overflow-hidden">
        <img
          src="/assets/bento/el_otp_sheet_fade.png"
          alt="Маскировка по Закону № 99-З и OTP подтверждение"
          class="max-h-[176px] w-auto object-contain object-top"
        />
      </div>
    </div>

    <!-- 7. Row 3, Cols 4-6: RBAC & Policy -->
    <div
      class="bento-tile col-span-3 row-span-1"
      style="grid-column: 4 / 7; grid-row: 3 / 4;"
    >
      <div class="flex items-center justify-between gap-2">
        <span class="bento-eyebrow text-[#4A5058]">Контроль доступа</span>
        <svg class="w-4 h-4 text-[#0E7683] shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/></svg>
      </div>
      <div class="bento-title-sm text-[14px]">RBAC + Лимиты</div>
      <div class="bento-label text-[10px]">Ролевой доступ без утечек</div>
    </div>

    <!-- 8. Row 4, Cols 4-6: Malachite Battery-Style Pill -->
    <div
      class="bento-tile bento-tile--center col-span-3 row-span-1"
      style="grid-column: 4 / 7; grid-row: 4 / 5;"
    >
      <div class="bento-battery-pill text-[13px] whitespace-nowrap">
        100% E2E &amp; Safety
      </div>
      <div class="bento-label text-[10px] mt-1.5">Все проверки пройдены</div>
    </div>

    <!-- 9. Row 3-4, Cols 7-9: Langfuse + Judge -->
    <div
      class="bento-tile col-span-3 row-span-2 !pb-0"
      style="grid-column: 7 / 10; grid-row: 3 / 5;"
    >
      <div class="shrink-0">
        <span class="bento-eyebrow text-[#005E7F]">Трассировка LLM</span>
        <div class="bento-title-sm mt-0.5">Langfuse + Judge 1.00</div>
      </div>
      <div class="flex-1 min-h-0 flex items-end justify-center mt-2 overflow-hidden">
        <img
          src="/assets/bento/el_langfuse_fade.png"
          alt="Langfuse трассировка и Judge 1.00"
          class="max-h-[176px] w-full object-contain object-top rounded-t-lg"
        />
      </div>
    </div>

    <!-- 10. Row 3-4, Cols 10-12: Grafana Audit -->
    <div
      class="bento-tile col-span-3 row-span-2 !pb-0"
      style="grid-column: 10 / 13; grid-row: 3 / 5;"
    >
      <div class="shrink-0">
        <span class="bento-eyebrow text-[#0E7683]">Наблюдаемость</span>
        <div class="bento-title-sm mt-0.5">Grafana + Loki ИБ 24/7</div>
      </div>
      <div class="flex-1 min-h-0 flex items-end justify-center mt-2 overflow-hidden">
        <img
          src="/assets/bento/el_grafana_fade.png"
          alt="Grafana и Loki ИБ 24/7"
          class="max-h-[176px] w-full object-contain object-top rounded-t-lg"
        />
      </div>
    </div>
  </AppleBentoGrid>
</template>
