---
theme: default
layout: default
title: Бизнес-банк AI-Ассистент — Презентация прототипа
addons:
  - slidev-addon-studio
  - slidev-addon-gsap
transition: slide-left
aspectRatio: 16/9
colorSchema: light
fonts:
  sans: Inter
---

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">01 · ПРОБЛЕМА И ЦЕННОСТЬ</span>
  <span class="sl-counter">01 / 11</span>
  </div>
  <h1 class="sl-title">Бизнес-банк в 1 диалог: <span v-mark="{ at: 1, type: 'underline', color: '#0E7683', strokeWidth: 2.5, padding: 2 }">минус 80%</span> рутины ИП</h1>
  <p class="sl-sub">AI-ассистент для ежедневных платежей, ЕРИП, налогов и контроля счетов без ручного ввода реквизитов</p>
</div>

<div class="flex-1 min-h-0 pointer-events-none"></div>

<v-drag pos="640,165,260,_">
  <BgRobot :size="260" :opacity="0.065" :rotate="-10" />
</v-drag>

<v-drag pos="42,140,395,_">
  <div class="sl-enter-up sl-d1 inline-flex items-center gap-2 px-3.5 py-1.5 rounded-xl text-white text-xs font-semibold shadow-sm" style="background: var(--ai-gradient);">
  <svg class="w-3.5 h-3.5 shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3l1.9 5.8H20l-4.9 3.6 1.9 5.8L12 14.6l-5 3.6 1.9-5.8L4 8.8h6.1z" /></svg>
  <span>СберБизнес BY · ИП Смирнов А.С. · УНП 193456789</span>
  </div>
</v-drag>

<v-drag pos="42,188,505,_">
  <div class="sl-card sl-enter-up sl-d1 flex items-center gap-3">
  <div class="sl-icon-box">
  <svg class="w-4 h-4 sl-icon-draw" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path pathLength="100" d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"/></svg>
  </div>
  <div>
  <div class="text-sm font-bold leading-tight">Задача словами или фото счёта</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Без навигации по сложным меню и анкетам</div>
  </div>
  </div>
</v-drag>

<v-drag pos="42,266,505,_">
  <div class="sl-card sl-enter-up sl-d2 flex items-center gap-3">
  <div class="sl-icon-box">
  <svg class="w-4 h-4 sl-icon-draw" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline pathLength="100" points="22 12 18 12 15 21 9 3 6 12 2 12"/></svg>
  </div>
  <div>
  <div class="text-sm font-bold leading-tight">Автосборка черновика и поиск ЕРИП</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Реквизиты и остатки счетов подставляются сами</div>
  </div>
  </div>
</v-drag>

<v-drag pos="42,344,505,_">
  <div class="sl-card sl-enter-up sl-d3 flex items-center gap-3">
  <div class="sl-icon-box">
  <svg class="w-4 h-4 sl-icon-draw" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect pathLength="100" x="3" y="11" width="18" height="11" rx="2" ry="2"/><path pathLength="100" d="M7 11V7a5 5 0 0 1 10 0v4"/></svg>
  </div>
  <div>
  <div class="text-sm font-bold leading-tight">Списание только по вашему OTP</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Явное подтверждение человеком перед оплатой</div>
  </div>
  </div>
</v-drag>

<v-drag pos="42,428,515,_">
  <div v-click="1" class="anim-up flex flex-wrap gap-2">
  <span class="sl-pill"><span class="sl-dot"></span>РБ: BYN · ЕРИП · УСН</span>
  <span class="sl-pill"><span class="sl-dot"></span>Zero-PII контур</span>
  <span class="sl-pill"><span class="sl-dot"></span>Подтверждение OTP + RBAC</span>
  </div>
</v-drag>

<v-drag pos="598,132,168,_">
  <div class="sl-enter-pop sl-d2 sl-phone w-[166px]">
  <img src="/assets/ui_01_home.png" alt="Главный экран СберБизнес BY: баланс 485 200,00 BYN" />
  </div>
</v-drag>

<v-drag pos="741,396,196,_">
<div v-click="2" class="anim-right flex items-center">
  <span class="sl-callout-dot"></span>
  <span class="sl-callout-line"></span>
  <div class="sl-callout px-3 py-1.5 text-[11px] font-bold whitespace-nowrap">Вся рутина в 1 тапе</div>
  </div>
</v-drag>

<!--
Тайминг: 0:00 – 0:25 (~25 сек)
[На экране сразу] Заголовок «Бизнес-банк в 1 диалог: минус 80% рутины ИП», 3 карточки слева и экран телефона справа (баланс 485 200,00 BYN).
«Добрый день! Я представляю AI-ассистента для бизнес-банка в Беларуси. Каждый день предприниматель тратит время на одно и то же: ищет нужный раздел в меню, перебивает длинные номера счетов с бумажных квитанций и сверяет остатки. Мы превратили эту рутину в один понятный диалог: вы просто пишете задачу своими словами или фотографируете счёт — ассистент сам собирает черновик, а деньги списываются только после вашего подтверждения».

[Клик 1 — подчёркивание «минус 80%» и 3 бейджа внизу]
«И всё это заточено именно под наш рынок: белорусский рубль, ЕРИП, налоги по УСН, строгая защита личных данных и подтверждение операций по SMS-коду».

[Клик 2 — выноска «Вся рутина в 1 тапе» у телефона]
«Вход в ассистента — буквально в одно касание прямо с главного экрана банка».
-->

---
morph:
  duration: 0.45
  ease: power2.inOut
---

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">02 · ПРОБЛЕМА И РЕШЕНИЕ</span>
  <span class="sl-counter">02 / 11</span>
  </div>
  <h1 class="sl-title">От 10 ручных шагов и опечаток — к ~10 секундам в чате</h1>
  <p class="sl-sub">Сравнение ежедневной оплаты для ИП Смирнова А.С. (УСН 6%)</p>
</div>

<div class="grid grid-cols-2 gap-6 flex-1 min-h-0">
  <div class="sl-enter-left sl-d1 rounded-2xl p-5 flex flex-col justify-between border border-[#DCE0EC]" style="background: var(--muted-surface); opacity: 0.92;">
  <div class="flex items-center justify-between gap-2 pb-3 border-b border-[#DCE0EC]">
  <h2 class="m-0 font-extrabold text-[#596068] whitespace-nowrap" style="font-size: 16px; line-height: 1.25;">Как сейчас в ДБО</h2>
  <span class="sl-badge sl-badge-muted">Ручной ввод</span>
  </div>
  <div class="flex-1 min-h-0"></div>
  <div class="flex items-baseline justify-between pt-3 border-t border-[#DCE0EC]">
  <span class="text-2xl font-extrabold text-[#596068]"><CountUp :from="0" :to="3" :duration="1800" :delay="480" />–<CountUp :from="0" :to="5" :duration="3000" :delay="480" /> мин</span>
  <span class="text-xs font-semibold text-[#596068]">на операцию · риск опечатки</span>
  </div>
  </div>

  <div class="sl-enter-right sl-d2 sl-callout rounded-2xl p-5 flex flex-col justify-between">
  <div class="flex items-center justify-between gap-2 pb-3 border-b border-[#DCE0EC]">
  <h2 class="m-0 font-extrabold text-[#1F1F22] whitespace-nowrap" style="font-size: 16px; line-height: 1.25;">С нашим AI-ассистентом</h2>
  <span class="sl-badge sl-badge-green">AI-диалог</span>
  </div>
  <div class="flex-1 min-h-0"></div>
  <div class="flex items-baseline justify-between pt-3 border-t border-[#DCE0EC]">
  <span v-mark="{ at: 1, type: 'circle', color: '#0E7683', strokeWidth: 2, padding: 6 }" class="inline-block text-2xl font-extrabold text-[#0E7683]">~<CountUp :to="10" :duration="1000" :delay="480" /> сек</span>
  <span class="text-xs font-semibold text-[#4A5058]">0 ручного ввода · −80% времени</span>
  </div>
  </div>
</div>

<v-drag pos="62,200,396,_">
  <div class="px-3 py-2.5 rounded-xl bg-white/80 border border-[#DCE0EC] text-xs font-semibold text-[#596068] flex items-center gap-2.5">
  <span class="sl-step-num sl-step-num-muted">1</span>
  <span>Найти нужный раздел в меню</span>
  </div>
</v-drag>

<v-drag pos="62,262,396,_">
  <div class="px-3 py-2.5 rounded-xl bg-white/80 border border-[#DCE0EC] text-xs font-semibold text-[#596068] flex items-center gap-2.5">
  <span class="sl-step-num sl-step-num-muted">2</span>
  <span>Искать в дереве ЕРИП или истории</span>
  </div>
</v-drag>

<v-drag pos="62,324,396,_">
  <div class="px-3 py-2.5 rounded-xl bg-white/80 border border-[#DCE0EC] text-xs font-semibold text-[#596068] flex items-center gap-2.5">
  <span class="sl-step-num sl-step-num-muted">3</span>
  <span>Перебить 28 символов IBAN вручную</span>
  </div>
</v-drag>

<v-drag pos="62,386,396,_">
  <div class="px-3 py-2.5 rounded-xl bg-white/80 border border-[#DCE0EC] text-xs font-semibold text-[#596068] flex items-center gap-2.5">
  <span class="sl-step-num sl-step-num-muted">4</span>
  <span>Бояться ошибиться в сумме</span>
  </div>
</v-drag>

<v-drag pos="522,200,224,_">
  <div class="px-3 py-2.5 rounded-xl bg-[#E6F5EE] border border-[#0E7683]/20 text-xs font-semibold text-[#1F1F22] flex items-center gap-2">
  <span class="sl-step-num sl-step-num-green">1</span>
  <span>Запрос текстом или фото</span>
  </div>
</v-drag>

<v-drag pos="522,262,224,_">
  <div class="px-3 py-2.5 rounded-xl bg-[#E6F5EE] border border-[#0E7683]/20 text-xs font-semibold text-[#1F1F22] flex items-center gap-2">
  <span class="sl-step-num sl-step-num-green">2</span>
  <span>Агент находит реквизиты</span>
  </div>
</v-drag>

<v-drag pos="522,324,224,_">
  <div class="px-3 py-2.5 rounded-xl bg-[#E6F5EE] border border-[#0E7683]/20 text-xs font-semibold text-[#1F1F22] flex items-center gap-2">
  <span class="sl-step-num sl-step-num-green">3</span>
  <span>1 тап на слайдере</span>
  </div>
</v-drag>

<v-drag pos="522,386,224,_">
  <div class="px-3 py-2.5 rounded-xl bg-[#E6F5EE] border border-[#0E7683]/20 text-xs font-semibold text-[#1F1F22] flex items-center gap-2">
  <span class="sl-step-num sl-step-num-green">4</span>
  <span>Сверка и OTP-код</span>
  </div>
</v-drag>

<v-drag pos="758,222,160,_">
  <div v-click="1" data-morph="sliders-callout" class="anim-pop sl-callout p-2 flex flex-col items-center gap-1.5">
  <img src="/assets/el_sliders_callout.png" class="max-h-[144px] object-contain rounded" alt="Горизонтальные слайдеры выбора операции и счёта" />
  <span class="text-[10px] font-bold text-[#005E7F]">Выбор в 1 касание</span>
  </div>
</v-drag>

<!--
Тайминг: 0:25 – 0:50 (~25 сек)
[На экране сразу] Сравнение «Как сейчас в ДБО» (3–5 мин, 4 ручных шага) против «С нашим AI-ассистентом» (~10 сек, 0 ручного ввода).
«Давайте посмотрим на реальную боль нашего ИП Смирнова. Сейчас, чтобы оплатить счёт или найти услугу в ЕРИП, нужно прыгать по вкладкам и вручную перебивать 28 символов IBAN — это 3–5 минут на простую операцию и постоянный риск опечатки. С нашим ассистентом ручной ввод исчезает: вы кидаете текст или фото, а дальше просто проверяете готовый черновик».

[Клик 1 — обводка «~10 сек» и карточка слайдеров справа «Выбор в 1 касание»]
«Вместо длинных анкет — удобные горизонтальные слайдеры: выбираете счёт или операцию одним движением пальца, и за ~10 секунд всё готово к подписи».
-->

---

<script setup lang="ts">
import { onMounted } from 'vue'
import { usePos, useTwo, useTl } from 'slidev-addon-gsap'

const pos = usePos()
const two = useTwo()
const tl = useTl()

onMounted(() => {
  const opts = {
    stroke: '#0E7683',
    linewidth: 1.8,
    head: 'stealth',
    radius: 12,
  }

  const arrow1 = two.front.mkPath(opts)
    .M(pos('.s3-phone-a@r')[0].sub(0, 115))
    .h(16)
    .V(pos('.s3-phone-b@t')[0].sub(0, 12))
    .H(pos('.s3-c1@l')[0].sub(18, 0))
    .V('.s3-c1@l')
    .L('.s3-c1@l')

  const arrow2 = two.front.mkPath(opts)
    .M(pos('.s3-phone-b@r')[0].sub(0, 88))
    .HVH('.s3-c2@l', 0.5)

  const arrow3 = two.front.mkPath(opts)
    .M(pos('.s3-phone-b@r')[0].add(0, 30))
    .HVH('.s3-c3@l', 0.5)

  tl.step()
    .from(arrow1, { end: 0, duration: 0.45, ease: 'power2.out' })
    .step()
    .from(arrow2, { end: 0, duration: 0.45, ease: 'power2.out' })
    .step()
    .from(arrow3, { end: 0, duration: 0.45, ease: 'power2.out' })
    .step()
})
</script>

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">03 · ПРОДУКТ В ДЕЙСТВИИ</span>
  <span class="sl-counter">03 / 11</span>
  </div>
  <h1 class="sl-title">Умный диалог: от фото квитанции и слайдеров до черновика</h1>
  <p class="sl-sub">Два сквозных сценария без анкет: быстрое уточнение и локальный OCR с поиском по ЕРИП</p>
</div>

<div class="flex-1 min-h-0 pointer-events-none"></div>

<v-drag pos="70,126,164,_">
  <div class="sl-enter-up sl-d1 sl-phone s3-phone-a w-[162px]">
  <PhoneLens src="/assets/ui_02_ai_sliders.png" alt="Экран AI-чата с горизонтальными слайдерами уточнения" />
  </div>
</v-drag>

<v-drag pos="76,482,152,_">
  <div class="flex justify-center">
<span class="sl-pill">Сценарий А · Слайдеры</span>
  </div>
</v-drag>

<v-drag pos="272,126,164,_">
  <div class="sl-enter-up sl-d2 sl-phone s3-phone-b w-[162px]">
  <PhoneLens src="/assets/ui_03_ai_ocr_draft.png" alt="Экран AI-чата с локальным OCR и черновиком ЕРИП" />
  </div>
</v-drag>

<v-drag pos="270,482,168,_">
  <div class="flex justify-center">
  <span class="sl-pill">Сценарий Б · Фото и ЕРИП</span>
  </div>
</v-drag>

<v-drag pos="486,128,452,_">
  <div v-click="1" data-morph="sliders-callout" class="anim-right sl-callout s3-c1 p-3 flex items-center gap-4">
  <img src="/assets/el_sliders_callout.png" class="w-[155px] h-[88px] object-contain rounded bg-[#F5F8FC] p-1 border border-[#DCE0EC]" alt="Увеличенная вырезка слайдеров" />
  <div>
  <div class="text-[10px] font-bold text-[#0E7683] uppercase tracking-wider">Выноска 01</div>
  <div class="text-sm font-extrabold mt-0.5">Уточнение в 1 тап</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Слайдеры вместо длинных анкет</div>
  </div>
  </div>
</v-drag>

<v-drag pos="486,258,452,_">
  <div v-click="2" class="anim-right sl-callout s3-c2 p-3 flex items-center gap-4">
  <img src="/assets/el_ocr_badge_callout.png" class="w-[155px] h-[88px] object-contain rounded bg-[#F5F8FC] p-1 border border-[#DCE0EC]" alt="Увеличенная вырезка бейджа Локальный OCR Zero-PII" />
  <div>
  <div class="text-[10px] font-bold text-[#0E7683] uppercase tracking-wider">Выноска 02</div>
  <div class="text-sm font-extrabold mt-0.5">Фото читается локально</div>
  <div class="text-xs text-[#4A5058] mt-0.5">OCR в браузере, 0 утечек</div>
  </div>
  </div>
</v-drag>

<v-drag pos="486,388,452,_">
  <div v-click="3" class="anim-right sl-callout s3-c3 p-3 flex items-center gap-4">
  <img src="/assets/el_draft_card_callout.png" class="w-[155px] h-[88px] object-contain rounded bg-[#F5F8FC] p-1 border border-[#DCE0EC]" alt="Увеличенная вырезка черновика ЕРИП" />
  <div>
  <div class="text-[10px] font-bold text-[#0E7683] uppercase tracking-wider">Выноска 03</div>
  <div class="text-sm font-extrabold mt-0.5">Живой поиск по ЕРИП</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Понимает даже БГУИР и ИМНС</div>
  </div>
  </div>
</v-drag>

<!--
Тайминг: 0:50 – 1:35 (~45 сек)
[На экране сразу] Два экрана телефонов: слева «Сценарий А · Слайдеры», справа «Сценарий Б · Фото и ЕРИП».
«Вот как это выглядит в руках пользователя на двух самых частых сценариях, которые мы покажем и на живом демо».

[Клик 1 — стрелка к Выноске 01 «Уточнение в 1 тап»]
«Первый сценарий — когда запрос неполный. Человек пишет просто: "переведи на номер". Агент не выдаёт ошибку и не заставляет писать длинное сообщение, а сразу выводит в чат слайдеры с уже подгруженными остатками счетов — уточнение в один тап».

[Клик 2 — стрелка к Выноске 02 «Фото читается локально»]
«Второй сценарий — оплата по фото бумажной квитанции. Важная деталь: распознавание текста срабатывает локально прямо в браузере на устройстве, ни одна фотография с личными данными не уходит наружу».

[Клик 3 — стрелка к Выноске 03 «Живой поиск по ЕРИП»]
«Дальше агент сам находит нужную услугу в живом дереве ЕРИП — понимает даже сокращения вроде БГУИР или ИМНС — и собирает готовую карточку черновика».
-->

---

<script setup lang="ts">
import { onMounted } from 'vue'
import { usePos, useTwo, useTl } from 'slidev-addon-gsap'

const pos = usePos()
const two = useTwo()
const tl = useTl()

onMounted(() => {
  const arrow1 = two.front.mkPath({
    stroke: '#0E7683',
    linewidth: 1.8,
    head: 'stealth',
    radius: 12,
  })
    .M(pos('.s4-phone-a@r')[0].sub(0, 105))
    .h(16)
    .V(pos('.s4-phone-b@t')[0].sub(0, 12))
    .H(pos('.s4-c1@l')[0].sub(18, 0))
    .V('.s4-c1@l')
    .L('.s4-c1@l')

  tl.step()
    .from(arrow1, { end: 0, duration: 0.45, ease: 'power2.out' })
    .step()
    .step()
    .step()
})
</script>

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">04 · B2B ДОКУМЕНТЫ И ПРОГНОЗ</span>
  <span class="sl-counter">04 / 11</span>
  </div>
  <h1 class="sl-title">B2B-платежи PAYDOCBY: от статуса документа к прогнозу кассы</h1>
  <p class="sl-sub">Горизонтальная лента платёжных поручений, шторка деталей и объяснимый прогноз остатка</p>
</div>

<div class="flex-1 min-h-0 pointer-events-none"></div>

<v-drag pos="70,126,164,_">
  <div class="sl-enter-up sl-d1 sl-phone s4-phone-a w-[162px]">
  <PhoneLens src="/assets/ui_06_b2b_doc_sliders.png" alt="B2B лента документов PAYDOCBY и прогноз кассы" />
  </div>
</v-drag>

<v-drag pos="90,482,124,_">
  <div class="flex justify-center">
  <span class="sl-pill">Лента PAYDOCBY</span>
  </div>
</v-drag>

<v-drag pos="272,126,164,_">
  <div class="sl-enter-up sl-d2 sl-phone s4-phone-b w-[162px]">
  <PhoneLens src="/assets/ui_07_b2b_doc_sheet.png" alt="Шторка деталей платёжного документа" />
  </div>
</v-drag>

<v-drag pos="281,482,146,_">
  <div class="flex justify-center">
  <span class="sl-pill">Шторка реквизитов</span>
  </div>
</v-drag>

<v-drag pos="486,144,452,_">
  <div v-click="1" class="anim-right sl-callout s4-c1 p-3 flex items-center gap-4">
  <img src="/assets/el_doc_slider_callout.png" class="w-[155px] h-[90px] object-contain rounded bg-[#F5F8FC] p-1 border border-[#DCE0EC]" alt="Увеличенная вырезка слайдера документов PAYDOCBY" />
  <div>
  <div class="text-[10px] font-bold text-[#0E7683] uppercase tracking-wider">ЛЕНТА ДОКУМЕНТОВ</div>
  <div class="text-sm font-extrabold mt-0.5">Статусы в 1 ленте</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Слайдер поручений и быстрая фильтрация</div>
  </div>
  </div>
</v-drag>

<v-drag pos="486,282,452,_">
  <div v-click="2" class="anim-right sl-card p-3.5 flex items-center gap-3.5">
  <div class="sl-icon-box">
  <svg class="w-4 h-4 sl-vclick-draw" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline pathLength="100" points="23 6 13.5 15.5 8.5 10.5 1 18"/><polyline pathLength="100" points="17 6 23 6 23 12"/></svg>
  </div>
  <div>
  <div class="text-[10px] font-bold text-[#0E7683] uppercase tracking-wider">ПРОГНОЗ ОСТАТКА</div>
  <div class="text-sm font-extrabold mt-0.5">Прогноз кассового разрыва</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Расчёт по остаткам Р/С и копилки УСН 6%</div>
  </div>
  </div>
</v-drag>

<v-drag pos="486,388,452,_">
  <div v-click="3" class="anim-right sl-card p-3.5 flex items-center gap-3.5">
  <div class="sl-icon-box">
  <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><line x1="12" y1="16" x2="12" y2="12"/><line x1="12" y1="8" x2="12.01" y2="8"/></svg>
  </div>
  <div>
  <div class="text-[10px] font-bold text-[#0E7683] uppercase tracking-wider">ПРОЗРАЧНАЯ ЛОГИКА</div>
  <div class="text-sm font-extrabold mt-0.5">Прозрачное объяснение</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Факты отделены от допущений прогноза</div>
  </div>
  </div>
</v-drag>

<!--
Тайминг: 1:35 – 2:05 (~30 сек)
[На экране сразу] Два экрана: слева «Лента PAYDOCBY», справа «Шторка реквизитов».
«Теперь B2B-сценарии для работы с платёжными поручениями PAYDOCBY».

[Клик 1 — стрелка к выноске «Статусы в 1 ленте»]
«В чате предприниматель или бухгалтер получает компактную горизонтальную ленту документов со статусами: подписан, в обработке или требует внимания. По тапу открывается шторка со всеми реквизитами».

[Клик 2 — карточка «Прогноз кассового разрыва»]
«Плюс агент умеет считать прогноз кассового разрыва по текущим остаткам расчётного счёта и налоговой копилки УСН 6%».

[Клик 3 — карточка «Прозрачное объяснение»]
«И каждую цифру он объясняет по-человечески: чётко отделяет реальные факты по счетам от допущений прогноза».
-->

---

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">05 · ВЫПИСКИ И РЕКВИЗИТЫ В 1 КАСАНИЕ</span>
  <span class="sl-counter">05 / 11</span>
  </div>
  <h1 class="sl-title">Реквизиты и PDF-выписка — за один запрос</h1>
  <p class="sl-sub">Отправка реквизитов контрагенту и объединённая выписка по всем счетам в 1 касание</p>
</div>

<div class="flex-1 min-h-0 pointer-events-none"></div>

<v-drag pos="42,124,375,415">
  <div class="sl-enter-up sl-d1 relative rounded-[20px] bg-white border border-[#DCE0EC] shadow-[0_8px_28px_rgba(15,23,42,0.06)] p-4 flex flex-col gap-3">
  <div v-click="1" class="sl-border-beam !absolute inset-0 rounded-[20px] pointer-events-none"></div>
  <div class="flex items-center justify-between gap-2">
  <span class="text-sm font-extrabold text-[#1F1F22] leading-tight">Объединённая PDF-выписка</span>
  <span class="sl-badge sl-badge-green shrink-0">order_certificate</span>
  </div>
  <div class="w-full py-1 flex items-center justify-center">
  <img src="/assets/bento/el_statement_alpha.png" class="max-h-[296px] w-auto object-contain drop-shadow-[0_14px_28px_rgba(15,23,42,0.12)]" alt="Объединённая PDF-выписка по всем счетам с чипами периода" />
  </div>
  <div v-click="1" class="anim-up flex flex-wrap gap-2 justify-center">
  <span class="sl-pill whitespace-nowrap"><span class="sl-dot"></span>2 счёта → 1 PDF</span>
  <span class="sl-pill whitespace-nowrap"><span class="sl-dot"></span>Выбор периода чипами</span>
  </div>
  </div>
</v-drag>

<v-drag pos="430,124,509,275">
  <div class="sl-enter-up sl-d2 rounded-[20px] bg-white border border-[#DCE0EC] shadow-[0_8px_28px_rgba(15,23,42,0.06)] p-4 flex items-center justify-between gap-3.5">
  <div class="flex flex-col justify-between gap-2.5 min-w-0 flex-1">
  <div class="flex flex-col items-start gap-1.5">
  <span class="sl-badge sl-badge-green">get_account_details</span>
  <span class="text-sm font-extrabold text-[#1F1F22] leading-tight">Реквизиты счёта</span>
  </div>
  <div class="text-xs font-medium text-[#4A5058] leading-snug">УНП, IBAN и БИК карточкой прямо в чате</div>
  <div class="text-[11px] font-bold text-[#0E7683] tracking-tight">Копировать · Поделиться · PDF</div>
  </div>
  <div class="shrink-0 flex items-center justify-center">
  <img src="/assets/bento/el_requisites_alpha.png" class="max-h-[210px] w-auto object-contain drop-shadow-[0_14px_28px_rgba(15,23,42,0.12)]" alt="Интерактивная карточка реквизитов счёта ООО РомашкаБел" />
  </div>
  </div>
</v-drag>

<v-drag pos="442,404,496,_">
  <div v-click="2" class="anim-up rounded-[20px] bg-gradient-to-br from-white to-[#E6F5EE] border border-[#0E7683]/20 shadow-[0_8px_24px_rgba(14,118,131,0.08)] px-4 py-3.5 flex flex-col gap-2.5">
  <div class="flex items-center justify-between gap-2">
  <div class="flex items-center gap-2 min-w-0">
  <span class="text-xs font-semibold text-[#596068] line-through whitespace-nowrap">6 экранов меню</span>
  <span class="text-xs font-bold text-[#596068]">→</span>
  <span class="text-sm font-extrabold text-[#0E7683] whitespace-nowrap">1 запрос в чате</span>
  </div>
  <span class="sl-badge sl-badge-green shrink-0">В 1 касание</span>
  </div>
  <div class="flex items-center justify-between gap-1.5 pt-0.5">
  <span class="px-2.5 py-1 rounded-lg bg-white border border-[#DCE0EC] text-[11px] font-bold text-[#1F1F22] whitespace-nowrap shadow-xs">Запрос</span>
  <AnimatedBeamArrow />
  <span class="px-2.5 py-1 rounded-lg bg-white border border-[#DCE0EC] text-[11px] font-bold text-[#1F1F22] whitespace-nowrap shadow-xs">Чип периода</span>
  <AnimatedBeamArrow :delay="0.45" />
  <span class="px-2.5 py-1 rounded-lg bg-[#0E7683] text-[11px] font-bold text-white whitespace-nowrap shadow-xs">PDF / Шеринг</span>
  </div>
  </div>
</v-drag>

<!--
Тайминг: 2:05 – 2:30 (~25 сек)
[На экране сразу] Слева карточка «Объединённая PDF-выписка» (order_certificate), справа карточка «Реквизиты счёта» (get_account_details).
«Ещё две вещи, которые нужны бизнесу каждый день — реквизиты для контрагентов и выписки для бухгалтерии. По запросу "дай реквизиты" инструмент get_account_details сразу отдаёт карточку с УНП, IBAN и БИК, где можно в один клик скопировать данные или отправить их партнёру кнопкой "Поделиться"».

[Клик 1 — подсветка выписки и пиллы «2 счёта → 1 PDF», «Выбор периода чипами»]
«А инструмент order_certificate собирает единую объединённую PDF-выписку сразу по двум счетам с удобным выбором периода чипами прямо в чате».

[Клик 2 — нижняя карточка «6 экранов меню → 1 запрос в чате»]
«Вместо шести экранов меню — один запрос, выбор периода и готовый PDF или шеринг. Но в банке скорость не имеет смысла без железного контроля безопасности».
-->

---

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">06 · БЕЗОПАСНОСТЬ И КОНТРОЛЬ</span>
  <span class="sl-counter">06 / 11</span>
  </div>
  <h1 class="sl-title">Агент готовит — человек подписывает. Данные под защитой контура</h1>
  <p class="sl-sub">Трёхуровневый контур доверия: локальный OCR, обезличивание Zero-PII и банковская верификация</p>
</div>

<div class="flex flex-col gap-3 flex-1 min-h-0">
  <div class="grid grid-cols-11 gap-2 items-center">
  <div class="sl-enter-left sl-d1 col-span-3 sl-card p-2.5 flex items-center gap-2.5">
  <span class="w-6 h-6 rounded-md bg-[#0E7683] text-white text-xs font-extrabold flex items-center justify-center shrink-0">1</span>
  <div>
  <div class="text-xs font-bold leading-tight">Мобильный UI и OCR</div>
  <div class="text-[10px] text-[#4A5058] mt-0.5">Сборка контекста на устройстве</div>
  </div>
  </div>
  <div class="sl-enter-pop sl-d2 col-span-1 flex justify-center text-[#0E7683]">
  <AnimatedBeamArrow />
  </div>
  <div class="sl-enter-up sl-d3 col-span-3 sl-callout p-2.5 flex items-center gap-2.5" style="background: var(--sber-green-soft);">
  <span class="w-6 h-6 rounded-md bg-[#0E7683] text-white text-xs font-extrabold flex items-center justify-center shrink-0">2</span>
  <div>
  <div class="text-xs font-bold leading-tight">AI-шлюз (Zero-PII)</div>
  <div class="text-[10px] text-[#4A5058] mt-0.5">Маскирование карт, IBAN, УНП</div>
  </div>
  </div>
  <div class="sl-enter-pop sl-d4 col-span-1 flex justify-center text-[#0E7683]">
  <AnimatedBeamArrow :delay="0.45" />
  </div>
  <div class="sl-enter-right sl-d5 col-span-3 sl-card p-2.5 flex items-center gap-2.5">
  <span class="w-6 h-6 rounded-md bg-[#0E7683] text-white text-xs font-extrabold flex items-center justify-center shrink-0">3</span>
  <div>
  <div class="text-xs font-bold leading-tight">Сервер банка</div>
  <div class="text-[10px] text-[#4A5058] mt-0.5">OTP, RBAC, 165-З, аудит</div>
  </div>
  </div>
  </div>

  <div class="grid grid-cols-2 gap-4 flex-1 min-h-0">
  <div class="sl-enter-up sl-d1 sl-card p-3.5 flex flex-col">
  <div class="flex items-center justify-between mb-2">
  <span class="text-sm font-extrabold">Списание только по OTP-коду</span>
  <span class="sl-badge sl-badge-green">HITL 2.0</span>
  </div>
  <div class="flex-1 min-h-0"></div>
  </div>

  <div class="sl-enter-up sl-d1 sl-card p-3.5 flex flex-col">
  <div class="flex items-center justify-between mb-2">
  <span class="text-sm font-extrabold">Роли (RBAC), 165-З и объяснимость</span>
  <span class="sl-badge sl-badge-warn">Контроль и аудит</span>
  </div>
  <div class="flex-1 min-h-0"></div>
  </div>
  </div>
</div>

<v-drag pos="58,252,162,_">
  <div class="sl-callout p-1 flex justify-center h-[238px] overflow-hidden">
  <img src="/assets/el_otp_sheet_callout.png" class="h-full w-auto object-contain rounded-lg" alt="Шторка подтверждения операции по OTP-коду" />
  </div>
</v-drag>

<v-drag pos="224,304,242,_">
  <div v-click="1" class="anim-right px-2.5 py-2.5 rounded-lg bg-[#F5F8FC] border border-[#DCE0EC] text-[10.5px] font-semibold flex items-center gap-2 whitespace-nowrap">
  <svg class="w-3.5 h-3.5 shrink-0 text-[#0E7683]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="20 6 9 17 4 12"/></svg>
  <span>Полные реквизиты и назначение</span>
  </div>
</v-drag>

<v-drag pos="224,352,242,_">
  <div v-click="1" class="anim-right px-2.5 py-2.5 rounded-lg bg-[#F5F8FC] border border-[#DCE0EC] text-[10.5px] font-semibold flex items-center gap-2 whitespace-nowrap">
  <svg class="w-3.5 h-3.5 shrink-0 text-[#0E7683]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="11" width="18" height="11" rx="2" ry="2"/><path d="M7 11V7a5 5 0 0 1 10 0v4"/></svg>
  <span>Ввод 6-значного SMS-кода</span>
  </div>
</v-drag>

<v-drag pos="224,400,242,_">
  <div v-click="1" class="anim-right px-2.5 py-2.5 rounded-lg bg-[#F5F8FC] border border-[#DCE0EC] text-[10.5px] font-semibold flex items-center gap-2 whitespace-nowrap">
  <svg class="w-3.5 h-3.5 shrink-0 text-[#0E7683]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><line x1="15" y1="9" x2="9" y2="15"/><line x1="9" y1="9" x2="15" y2="15"/></svg>
  <span>Отмена оставляет счёт нетронутым</span>
  </div>
</v-drag>

<v-drag pos="530,233,142,284">
  <div class="sl-phone-sleek w-[132px]">
  <img src="/assets/ui_05_rbac_explain_success.png" alt="Роли RBAC, проверка 165-З и объяснение расчёта" />
  </div>
</v-drag>

<v-drag pos="685,296,236,_">
  <div v-click="2" class="anim-right px-2.5 py-2.5 rounded-lg bg-[#FFF4E0] border border-[#F5D8A3] text-[#9A5200] text-[11px] font-semibold flex items-center gap-2 whitespace-nowrap">
  <svg class="w-3.5 h-3.5 shrink-0 sl-vclick-draw" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path pathLength="100" d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/></svg>
  <span>Бухгалтер (лимит 150 000 BYN)</span>
  </div>
</v-drag>

<v-drag pos="685,352,236,_">
  <div v-click="2" class="anim-right px-2.5 py-2.5 rounded-lg bg-[#FFE5E8] border border-[#FBC5CC] text-[#B80D2D] text-[11px] font-semibold flex items-center gap-2 whitespace-nowrap">
  <svg class="w-3.5 h-3.5 shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M10.29 3.86L1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z"/><line x1="12" y1="9" x2="12" y2="13"/><line x1="12" y1="17" x2="12.01" y2="17"/></svg>
  <span>Предупреждение по 165-З</span>
  </div>
</v-drag>

<v-drag pos="686,400,235,_">
  <div v-click="2" class="anim-right px-2.5 py-2.5 rounded-lg bg-[#E6F5EE] border border-[#B8E5D4] text-[#0E7683] text-[11px] font-semibold flex items-center gap-2 whitespace-nowrap">
  <svg class="w-3.5 h-3.5 shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/><line x1="16" y1="13" x2="8" y2="13"/><line x1="16" y1="17" x2="8" y2="17"/></svg>
  <span>Объяснение цифр и аудит-лог</span>
  </div>
</v-drag>

<!--
Тайминг: 2:30 – 3:05 (~35 сек)
[На экране сразу] Сверху цепочка из 3 шагов (Мобильный UI и OCR → AI-шлюз Zero-PII → Сервер банка), внизу OTP-шторка и экран ролей/165-З.
«Мы построили трёхуровневый контур защиты так, чтобы языковая модель физически не могла ни списать деньги, ни увидеть конфиденциальные данные клиента. На уровне шлюза все номера карт, IBAN и УНП маскируются ещё до обращения к модели».

[Клик 1 — 3 пункта у OTP-шторки слева]
«Во-первых, любое списание упирается в шторку подтверждения: клиент видит полные реквизиты и назначение, вводит 6-значный SMS-код, а кнопка "Отмена" оставляет счёт полностью нетронутым».

[Клик 2 — 3 пункта у экрана ролей и 165-З справа]
«Во-вторых, работает строгая ролевая модель: например, бухгалтер с лимитом 150 000 BYN подготовит черновик, но подписать его может только руководитель. Плюс срабатывает предупреждение по Закону РБ № 165-З и ведётся полный аудит-лог».
-->

---

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">07 · НАБЛЮДАЕМОСТЬ И АУДИТ</span>
  <span class="sl-counter">07 / 11</span>
  </div>
  <h1 class="sl-title">Langfuse и Grafana: судья ловит утечки и нарушения до прода</h1>
  <p class="sl-sub">Фоновый LLM-as-a-Judge, аудит ИБ в реальном времени и отсечение нарушений политики на синтетике</p>
</div>

<div class="flex-1 min-h-0 pointer-events-none"></div>

<v-drag pos="665,148,260,_">
  <div class="pointer-events-none">
  <BgNeural :size="260" :opacity="0.06" :rotate="-8" />
  </div>
</v-drag>

<v-drag pos="40,130,442,_">
  <LangfuseDrilldown />
</v-drag>

<v-drag pos="42,446,442,_">
  <div v-click="1" class="anim-up flex flex-wrap gap-2">
  <span class="sl-pill whitespace-nowrap"><span class="sl-dot"></span>Судья LLM-as-a-Judge</span>
  <span class="sl-pill whitespace-nowrap"><span class="sl-dot"></span>Без личных данных (Закон РБ № 99-З)</span>
  </div>
</v-drag>

<v-drag pos="496,130,442,_">
  <div class="sl-enter-pop sl-d2 sl-callout p-3.5 flex flex-col gap-2.5">
  <div class="flex items-center justify-between gap-2">
  <span class="text-xs font-extrabold text-[#1F1F22] leading-tight">Grafana + Loki: 95% Judge OK, ПДн и алерты ИБ</span>
  <span class="sl-badge sl-badge-green shrink-0">Grafana</span>
  </div>
  <div class="h-[238px] w-full rounded-lg border border-[#DCE0EC] bg-white p-1.5 flex items-center justify-center overflow-hidden">
  <img src="/assets/el_grafana_dashboard.png" class="max-h-full max-w-full object-contain rounded" alt="Grafana + Loki: 95% Judge OK, ПДн и алерты ИБ" />
  </div>
  </div>
</v-drag>

<v-drag pos="496,446,442,_">
  <div v-click="2" class="anim-up flex flex-wrap gap-2">
  <span class="sl-pill whitespace-nowrap"><span class="sl-dot"></span>Отсечение обхода политики</span>
  <span class="sl-pill whitespace-nowrap"><span class="sl-dot"></span>Контроль до выхода в прод</span>
  </div>
</v-drag>

<!--
Тайминг: 3:05 – 3:30 (~25 сек)
[На экране сразу] Слева живой список трейсов Langfuse, справа дашборд Grafana + Loki (95% Judge OK и алерты ИБ).
«Чтобы банк мог спокойно выводить агента в продакшн, мы встроили сквозную наблюдаемость в Langfuse и Grafana».

[Клик 1 — курсор открывает трейс Langfuse и показывает скор судьи; слева пиллы про Закон РБ № 99-З]
«Смотрите на экран: открываем любой диалог и видим дерево вызовов инструментов и оценку фонового судьи LLM-as-a-Judge — 1.00, без личных данных по Закону РБ № 99-З».

[Клик 2 — Zero-PII токены [CARD_1], [PHONE_1], [ACCOUNT_1] и пиллы под Grafana]
«А вот как выглядит защита конфиденциальных данных внутри трейса: номера карт, телефоны и счета заменены на токены [CARD_1], [PHONE_1] и [ACCOUNT_1]. Вместе с дашбордом Grafana это позволяет ловить любые попытки обхода политики ещё на тестах, до выхода в прод».
-->

---

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">08 · СЦЕНАРИИ И ПОКРЫТИЕ</span>
  <span class="sl-counter">08 / 11</span>
  </div>
  <h1 class="sl-title">Главные сценарии и тесты: 100% прохождение без утечек</h1>
  <p class="sl-sub">Живой отчёт 25/25 (MVP + сверх MVP), 40/40 B2B PAYDOCBY и матрица ролей</p>
</div>

<div class="flex-1 min-h-0 pointer-events-none"></div>

<v-drag pos="665,148,260,_">
  <div class="pointer-events-none">
  <BgShield :size="260" :opacity="0.06" :rotate="-10" />
  </div>
</v-drag>

<v-drag pos="42,124,288,_">
  <div class="sl-enter-pop sl-d1 sl-card">
  <div class="text-3xl font-extrabold text-[#0E7683] leading-none"><CountUp :to="25" :duration="800" :delay="480" /> / 25</div>
  <div class="text-sm font-bold mt-1.5">живых сценариев PASS</div>
  <div class="text-xs text-[#4A5058] mt-0.5">MVP 10/10 + Сверх MVP 15/15</div>
  </div>
</v-drag>

<v-drag pos="346,124,288,_">
  <div class="sl-enter-pop sl-d2 sl-card">
  <div class="text-3xl font-extrabold text-[#0E7683] leading-none"><CountUp :to="40" :duration="950" :delay="480" /> / 40</div>
  <div class="text-sm font-bold mt-1.5">B2B PAYDOCBY + 54/54 юнитов</div>
  <div class="text-xs text-[#4A5058] mt-0.5">100% точность выбора инструментов</div>
  </div>
</v-drag>

<v-drag pos="650,124,288,_">
  <div class="sl-enter-pop sl-d3 sl-card">
  <div class="text-3xl font-extrabold text-[#0E7683] leading-none"><span v-mark="{ at: 2, type: 'box', color: '#0E7683', strokeWidth: 2, padding: 4 }" class="inline-block"><CountUp :to="0" :from="0" :duration="600" :delay="480" /> / 0</span></div>
  <div class="text-sm font-bold mt-1.5">утечек ПДн и нарушений</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Зафиксировано в отчётах *.md</div>
  </div>
</v-drag>

<v-drag pos="42,250,442,_">
  <div class="sl-enter-up sl-d1 sl-card p-4 flex flex-col gap-2">
  <div class="flex items-center justify-between gap-2 mb-0.5">
  <span class="text-sm font-extrabold">Главные сценарии</span>
  <span class="sl-badge sl-badge-green">E2E PASS</span>
  </div>
  <div v-click="1" class="anim-up p-2 rounded-xl bg-[#F5F8FC] border border-[#DCE0EC] flex items-center gap-2.5">
  <div class="sl-icon-box">
  <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="9 11 12 14 22 4"/><path d="M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11"/></svg>
  </div>
  <span class="text-xs font-bold leading-tight">Уточнение и валидация сумм</span>
  </div>
  <div v-click="1" class="anim-up p-2 rounded-xl bg-[#F5F8FC] border border-[#DCE0EC] flex items-center gap-2.5">
  <div class="sl-icon-box">
  <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="17 1 21 5 17 9"/><path d="M3 11V9a4 4 0 0 1 4-4h14"/><polyline points="7 23 3 19 7 15"/><path d="M21 13v2a4 4 0 0 1-4 4H3"/></svg>
  </div>
  <span class="text-xs font-bold leading-tight">Повтор платежа + OTP (17010 -> 17020)</span>
  </div>
  <div v-click="1" class="anim-up p-2 rounded-xl bg-[#F5F8FC] border border-[#DCE0EC] flex items-center gap-2.5">
  <div class="sl-icon-box">
  <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="12" y1="20" x2="12" y2="10"/><line x1="18" y1="20" x2="18" y2="4"/><line x1="6" y1="20" x2="6" y2="16"/></svg>
  </div>
  <span class="text-xs font-bold leading-tight">ЕРИП, выписки, реквизиты и PAYDOCBY</span>
  </div>
  <div v-click="1" class="anim-up p-2 rounded-xl bg-[#F5F8FC] border border-[#DCE0EC] flex items-center gap-2.5">
  <div class="sl-icon-box">
  <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/></svg>
  </div>
  <span class="text-xs font-bold leading-tight">Блок ИМНС, АИС ИДО и IDOR 403</span>
  </div>
  </div>
</v-drag>

<v-drag pos="496,250,442,_">
  <div class="sl-enter-pop sl-d2 sl-card p-4 flex flex-col gap-2.5">
  <div class="flex items-center justify-between gap-2 mb-0.5">
  <span class="text-sm font-extrabold">Демо-роли (demo_users.md)</span>
  <span class="sl-badge sl-badge-muted">RBAC</span>
  </div>
  <div v-click="2" class="anim-right p-3 rounded-xl bg-[#E6F5EE] border border-[#B8E5D4] flex items-center justify-between gap-2">
  <div class="flex items-center gap-2.5 min-w-0">
  <svg class="w-4 h-4 shrink-0 text-[#0E7683]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"/><circle cx="12" cy="7" r="4"/></svg>
  <span class="text-xs font-bold text-[#1F1F22] whitespace-nowrap">ИП Смирнов / Васин</span>
  </div>
  <span class="text-[11px] font-semibold text-[#0E7683] whitespace-nowrap">Полный доступ + OTP</span>
  </div>
  <div v-click="2" class="anim-right p-3 rounded-xl bg-[#FFF4E0] border border-[#F5D8A3] flex items-center justify-between gap-2">
  <div class="flex items-center gap-2.5 min-w-0">
  <svg class="w-4 h-4 shrink-0 text-[#9A5200]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M23 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/></svg>
  <span class="text-xs font-bold text-[#1F1F22] whitespace-nowrap">Директор -> Финдиректор</span>
  </div>
  <span class="text-[11px] font-semibold text-[#9A5200] whitespace-nowrap">2 подписи ЮЛ > 10 000 BYN</span>
  </div>
  <div v-click="2" class="anim-right p-3 rounded-xl bg-[#FFE5E8] border border-[#FBC5CC] flex items-center justify-between gap-2">
  <div class="flex items-center gap-2.5 min-w-0">
  <svg class="w-4 h-4 shrink-0 text-[#B80D2D]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><line x1="4.93" y1="4.93" x2="19.07" y2="19.07"/></svg>
  <span class="text-xs font-bold text-[#1F1F22] whitespace-nowrap">Бухгалтер / Сотрудник 2к</span>
  </div>
  <span class="text-[11px] font-semibold text-[#B80D2D] whitespace-nowrap">Черновик без подписи (403)</span>
  </div>
  </div>
</v-drag>

<!--
Тайминг: 3:30 – 3:55 (~25 сек)
[На экране сразу] Три верхние цифры: 25 / 25 живых сценариев PASS, 40 / 40 B2B PAYDOCBY + 54/54 юнит-теста, 0 / 0 утечек и нарушений.
«Надёжность проверена не на словах, а прогонами: 25 из 25 живых сценариев (10 базовых и 15 сверх MVP), 40 из 40 B2B-сценариев PAYDOCBY, 54 юнит-теста и ноль утечек».

[Клик 1 — 4 главных сценария E2E PASS слева]
«Проверены все ключевые ветки: от валидации сумм и повтора платежа с OTP до ЕРИП, выписок, реквизитов и жёстких блокировок по ИМНС, АИС ИДО и IDOR 403».

[Клик 2 — рамка вокруг «0 / 0» и 3 демо-роли справа]
«И отдельно протестирована матрица ролей: от полного доступа ИП Смирнова и двух подписей директора с финдиректором до черновиков бухгалтера без права подписи».
-->

---

<div class="sl-header sl-enter-header">
  <div class="sl-meta">
  <span class="sl-eyebrow">09 · ИТОГИ И ДОРОЖНАЯ КАРТА</span>
  <span class="sl-counter">09 / 11</span>
  </div>
  <h1 class="sl-title">Готовый e2e-прототип: от рутины в меню к контролю в 2 тапа</h1>
  <p class="sl-sub">Подтверждённые показатели MVP, B2B/B2C-тестов и план следующего релиза</p>
</div>

<div class="mt-[130px] grid grid-cols-12 gap-4 flex-1 min-h-0">
  <div class="sl-enter-up sl-d1 col-span-7 sl-card p-4 flex flex-col">
  <div class="flex items-center justify-between mb-2">
  <span class="text-sm font-extrabold">Следующий релиз</span>
  <span class="sl-badge sl-badge-muted">Бэклог feature/</span>
  </div>
  <div class="flex-1 min-h-0"></div>
  </div>

  <div class="sl-enter-pop sl-d2 col-span-5 sl-card p-4 flex flex-col">
  <div class="flex items-center justify-between mb-2">
  <span class="text-sm font-extrabold">Финал операции в 2 тапа</span>
  <span class="sl-badge sl-badge-green">Готово к живому демо</span>
  </div>
  <div class="flex-1 min-h-0"></div>
  </div>
</div>

<v-drag pos="42,124,288,_">
  <div class="sl-enter-pop sl-d1 sl-card">
  <div class="text-3xl font-extrabold text-[#0E7683] leading-none"><CountUp :to="7" :duration="700" :delay="480" /> / 7</div>
  <div class="text-sm font-bold mt-1.5">базовых API · −80% времени</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Сквозные цепочки с журналом аудита</div>
  </div>
</v-drag>

<v-drag pos="346,124,288,_">
  <div class="sl-enter-pop sl-d2 sl-card">
  <div class="text-3xl font-extrabold text-[#0E7683] leading-none"><CountUp :to="100" :duration="950" :delay="480" />%</div>
  <div class="text-sm font-bold mt-1.5">все 25 + 40 сценариев PASS</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Сквозная проверка с расчётом и OTP</div>
  </div>
</v-drag>

<v-drag pos="650,124,288,_">
  <div class="sl-enter-pop sl-d3 sl-card">
  <div class="text-3xl font-extrabold text-[#0E7683] leading-none"><span v-mark="{ at: 2, type: 'box', color: '#0E7683', strokeWidth: 2, padding: 4 }" class="inline-block"><CountUp :to="0" :from="0" :duration="600" :delay="480" /> / 0</span></div>
  <div class="text-sm font-bold mt-1.5">утечек ПДн и инструментов</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Подтверждение за 2 тапа без утечек</div>
  </div>
</v-drag>

<v-drag pos="58,292,484,_">
  <div v-click="1" class="anim-up p-2.5 rounded-xl bg-[#F5F8FC] border border-[#DCE0EC] flex items-center gap-3">
  <div class="sl-icon-box">
  <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 1a3 3 0 0 0-3 3v8a3 3 0 0 0 6 0V4a3 3 0 0 0-3-3z"/><path d="M19 10v2a7 7 0 0 1-14 0v-2"/><line x1="12" y1="19" x2="12" y2="23"/></svg>
  </div>
  <div>
  <div class="text-sm font-bold leading-tight">Голосовой ввод на бегу</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Web Speech API рядом с камерой OCR</div>
  </div>
  </div>
</v-drag>

<v-drag pos="58,364,484,_">
  <div v-click="1" class="anim-up p-2.5 rounded-xl bg-[#F5F8FC] border border-[#DCE0EC] flex items-center gap-3">
  <div class="sl-icon-box">
  <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="12" y1="1" x2="12" y2="23"/><path d="M17 5H9.5a3.5 3.5 0 0 0 0 7h5a3.5 3.5 0 0 1 0 7H6"/></svg>
  </div>
  <div>
  <div class="text-sm font-bold leading-tight">«Безопасный вывод» для ИП</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Баланс минус налоги и автосписания</div>
  </div>
  </div>
</v-drag>

<v-drag pos="58,436,484,_">
  <div v-click="1" class="anim-up p-2.5 rounded-xl bg-[#F5F8FC] border border-[#DCE0EC] flex items-center gap-3">
  <div class="sl-icon-box">
  <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="1" y="4" width="22" height="16" rx="2" ry="2"/><line x1="1" y1="10" x2="23" y2="10"/></svg>
  </div>
  <div>
  <div class="text-sm font-bold leading-tight">Анти-подписки в 1 тап</div>
  <div class="text-xs text-[#4A5058] mt-0.5">Поиск забытых списаний с бизнес-карт</div>
  </div>
  </div>
</v-drag>

<v-drag pos="588,308,336,_">
  <div v-click="2" class="anim-pop sl-callout sl-border-beam p-3 w-full flex justify-center">
  <img src="/assets/el_success_card_callout.png" class="max-h-[116px] object-contain rounded" alt="Карточка выполненной операции: 45 000,00 BYN · TX-9008" />
  </div>
</v-drag>

<v-drag pos="585,452,344,_">
  <div class="flex flex-wrap gap-2 justify-center">
  <span class="sl-pill whitespace-nowrap"><span class="sl-dot"></span>Стенд готов к проверке</span>
  <span class="sl-pill whitespace-nowrap"><span class="sl-dot"></span>Синтетические данные РБ</span>
  </div>
</v-drag>

<!--
Тайминг: 3:55 – 4:15 (~20 сек)
[На экране сразу] Метрики 7 / 7 базовых API (−80% времени), 100% все 25 + 40 сценариев PASS, 0 / 0 утечек.
«Подводя итог: перед вами рабочий end-to-end прототип. Закрыты все 7 из 7 базовых API, пройдено 100% сценариев без единой утечки конфиденциальных данных».

[Клик 1 — 3 карточки следующего релиза слева]
«В следующем релизе мы добавим голосовой ввод на бегу, калькулятор "Безопасный вывод" для ИП и поиск забытых подписок по бизнес-картам в один тап».

[Клик 2 — рамка вокруг «0 / 0» и карточка выполненной операции справа]
«А уже сегодня весь путь до подтверждения платежа занимает буквально два тапа. Стенд полностью готов к живому демо!».
-->

---

<v-drag pos="16,14,150,123">
  <div class="bento-tile bento-tile--soft-green h-full w-full">
    <div class="flex items-center justify-between gap-1">
      <span class="bento-eyebrow text-[#0E7683]">До 30×</span>
      <span class="text-[9.5px] font-semibold text-[#596068] line-through">5 минут</span>
    </div>
    <div class="bento-kpi bento-grad-text bento-grad-sber text-[28px] whitespace-nowrap">~10 сек</div>
    <div class="bento-label text-[10px]">Сборка и проверка</div>
  </div>
</v-drag>

<v-drag pos="176,14,150,123">
  <div class="bento-tile h-full w-full">
    <div class="flex items-center justify-between gap-1">
      <span class="bento-title-sm text-[11.5px] leading-tight">OCR счетов<br />и накладных</span>
    </div>
    <div class="flex-1 min-h-0 flex items-end justify-center pt-1 overflow-hidden pointer-events-none select-none">
      <img src="/assets/bento/el_ocr_badge_bento.png" alt="OCR счетов и накладных" class="max-h-[56px] w-auto object-contain pointer-events-none select-none" />
    </div>
  </div>
</v-drag>

<v-drag pos="16,147,310,124">
  <div class="bento-tile h-full w-full">
    <div class="flex items-center justify-between gap-2 h-full">
      <div class="flex flex-col justify-between h-full shrink-0">
        <span class="bento-eyebrow text-[#0E7683]">What-If Сценарии</span>
        <div class="bento-title-sm text-[13px] leading-snug">Прогноз<br />кассовых разрывов</div>
        <span class="bento-label text-[9.5px]">УСН 6% и остатки BYN</span>
      </div>
      <div class="flex-1 min-w-0 h-full flex items-center justify-end overflow-hidden pointer-events-none select-none">
        <img src="/assets/bento/el_sliders_alpha.png" alt="What-If слайдеры прогноза" class="max-h-[94px] w-auto object-contain pointer-events-none select-none" />
      </div>
    </div>
  </div>
</v-drag>

<v-drag pos="336,14,310,257">
  <div class="bento-tile bento-tile--center h-full w-full !pb-0 !pt-3.5 !px-3" style="background: linear-gradient(180deg, #FFFFFF 0%, #EAF4F6 100%); border-color: rgba(14, 118, 131, 0.24);">
    <div class="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-white text-[10.5px] font-bold shadow-sm shrink-0" style="background: var(--bento-grad-sber);">
      <svg class="w-3 h-3 shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3l1.9 5.8H20l-4.9 3.6 1.9 5.8L12 14.6l-5 3.6 1.9-5.8L4 8.8h6.1z" /></svg>
      <span>СберБизнес AI</span>
    </div>
    <div class="text-[11.5px] font-bold text-[#1F1F22] mt-1.5 shrink-0">Единый диалог для ИП и ЮЛ</div>
    <div class="flex-1 min-h-0 w-full flex items-end justify-center mt-2 overflow-hidden pointer-events-none select-none">
      <img src="/assets/bento/ui_02_ai_sliders_fade.png" alt="СберБизнес AI интерфейс" class="h-full max-h-[180px] w-auto object-contain object-top drop-shadow-md pointer-events-none select-none" />
    </div>
  </div>
</v-drag>

<v-drag pos="656,14,308,257">
  <div class="bento-tile bento-tile--center h-full w-full" style="background: #FFFFFF; border-color: #DBE8EC;">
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
</v-drag>

<v-drag pos="16,281,229,257">
  <div class="bento-tile h-full w-full !pb-0">
    <div class="shrink-0">
      <span class="bento-eyebrow text-[#0E7683]">Zero-PII + Подпись</span>
      <div class="bento-title-sm mt-0.5">Закон 99-З + OTP</div>
    </div>
    <div class="flex-1 min-h-0 flex items-end justify-center mt-2 overflow-hidden pointer-events-none select-none">
      <img src="/assets/bento/el_otp_sheet_fade.png" alt="Маскировка по Закону № 99-З и OTP подтверждение" class="max-h-[176px] w-auto object-contain object-top pointer-events-none select-none" />
    </div>
  </div>
</v-drag>

<v-drag pos="255,281,229,123">
  <div class="bento-tile h-full w-full">
    <div class="flex items-center justify-between gap-2">
      <span class="bento-eyebrow text-[#4A5058]">Контроль доступа</span>
      <svg class="w-4 h-4 text-[#0E7683] shrink-0" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/></svg>
    </div>
    <div class="bento-title-sm text-[14px]">RBAC + Лимиты</div>
    <div class="bento-label text-[10px]">Ролевой доступ без утечек</div>
  </div>
</v-drag>

<v-drag pos="255,410,229,103">
  <div class="bento-tile bento-tile--center h-full w-full">
    <div class="bento-battery-pill text-[13px] whitespace-nowrap">100% E2E &amp; Safety</div>
    <div class="bento-label text-[10px] mt-1.5">Все проверки пройдены</div>
  </div>
</v-drag>

<v-drag pos="494,281,230,236">
<div class="bento-tile h-full w-full !pb-0">
    <div class="shrink-0">
      <span class="bento-eyebrow text-[#005E7F]">Трассировка LLM</span>
      <div class="bento-title-sm mt-0.5">Langfuse + Judge 1.00</div>
    </div>
    <div class="flex-1 min-h-0 flex items-end justify-center mt-2 overflow-hidden pointer-events-none select-none">
      <img src="/assets/bento/el_langfuse_fade.png" alt="Langfuse трассировка и Judge 1.00" class="max-h-[176px] w-full object-contain object-top rounded-t-lg pointer-events-none select-none" />
    </div>
  </div>
</v-drag>

<v-drag pos="730,281,230,257">
<div class="bento-tile h-full w-full !pb-0">
    <div class="shrink-0">
      <span class="bento-eyebrow text-[#0E7683]">Наблюдаемость</span>
      <div class="bento-title-sm mt-0.5">Grafana + Loki ИБ 24/7</div>
    </div>
    <div class="flex-1 min-h-0 flex items-end justify-center mt-2 overflow-hidden pointer-events-none select-none">
      <img src="/assets/bento/el_grafana_fade.png" alt="Grafana и Loki ИБ 24/7" class="max-h-[176px] w-full object-contain object-top rounded-t-lg pointer-events-none select-none" />
    </div>
  </div>
</v-drag>

<!--
Тайминг: 4:15 – 4:30 (~15 сек · экран для Q&A)
[На экране сразу] Единый Bento-экран со всеми цифрами и стеком.
«И на финальном экране — вся архитектура СберБизнес AI целиком, удобно оставить его для ваших вопросов: ускорение до ~10 секунд (до 30× быстрее ручного ввода), локальный OCR, What-If слайдеры, модели Qwen3 4B и Ministral 3B на 100% On-Premise GPU без облака, маскировка по Закону № 99-З, OTP, RBAC и сквозной аудит в Langfuse и Grafana. Спасибо, готовы ответить на вопросы!».
-->

---

<v-drag pos="42,76,210,396">
  <TeamMemberCard
    name="Алексей"
    initials="А"
    role="DevOps"
    highlight="Автор научных работ в изданиях по генеративному ИИ"
    telegram-handle="@Gray_Pikachu"
    qr-src="/assets/team/qr_alexey.svg"
    :variant="0"
  />
</v-drag>

<v-drag pos="268,90,210,396">
  <TeamMemberCard
    name="Кирилл"
    initials="К"
    role="Backend"
    highlight=">1 года коммерческого опыта · ИИ-ассистент для сотрудников"
    telegram-handle="@rustyspy"
    qr-src="/assets/team/qr_kirill.svg"
    :variant="1"
  />
</v-drag>

<v-drag pos="494,74,210,396">
  <TeamMemberCard
    name="Денис"
    initials="Д"
    role="Frontend & Геймдизайн"
    highlight="Разработчик игр и интерфейсов"
    telegram-handle="@dharrisss"
    qr-src="/assets/team/qr_denis.svg"
    :variant="2"
  />
</v-drag>

<v-drag pos="720,88,210,396">
  <TeamMemberCard
    name="Ангелина"
    initials="А"
    role="QA-инженер"
    highlight="Тестирование, E2E и контроль качества"
    telegram-handle="@Reyver8"
    qr-src="/assets/team/qr_angelina.svg"
    :variant="3"
  />
</v-drag>

<!--
Тайминг: 4:30 – 4:45 (~15 сек · контакты команды)
[На входе] На экране 4 карточки команды с ролями, опытом и Telegram QR-кодами.
«И в завершение — команда проекта: Алексей отвечает за DevOps и инфраструктуру, Кирилл — за бэкенд и AI-интеграции, Денис — за фронтенд и геймдизайн интерфейса, а Ангелина — за тестирование, E2E и контроль качества. На карточках наши Telegram-контакты — будем рады пообщаться и ответить на вопросы!».
-->
