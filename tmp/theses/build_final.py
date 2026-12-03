from pathlib import Path
from docx import Document
from docx.shared import Cm, Pt, RGBColor
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'output' / 'theses-final'
OUT.mkdir(parents=True, exist_ok=True)
d = Document()
s = d.sections[0]
s.page_width, s.page_height = Cm(21), Cm(29.7)
s.top_margin = s.bottom_margin = s.left_margin = s.right_margin = Cm(2)
for name in ['Normal', 'Title']:
    st = d.styles[name]
    st.font.name = 'Times New Roman'
    st.font.size = Pt(12)
    st.font.color.rgb = RGBColor(0, 0, 0)
    pf = st.paragraph_format
    pf.space_before = Pt(0)
    pf.space_after = Pt(4)
    pf.line_spacing = 1.08
    pf.widow_control = True
    lang = OxmlElement('w:lang')
    lang.set(qn('w:val'), 'uk-UA')
    st.element.get_or_add_rPr().append(lang)
    for border in st.element.xpath('./w:pPr/w:pBdr'):
        border.getparent().remove(border)
    fonts = st.element.get_or_add_rPr().get_or_add_rFonts()
    for key in list(fonts.attrib):
        if 'theme' in key.lower():
            del fonts.attrib[key]
    for attr in ['ascii', 'hAnsi', 'eastAsia', 'cs']:
        fonts.set(qn('w:' + attr), 'Times New Roman')
    for residue in st.element.xpath('./w:rPr/w:spacing | ./w:rPr/w:kern'):
        residue.getparent().remove(residue)
    for size in st.element.xpath('./w:rPr/w:szCs'):
        size.set(qn('w:val'), '24')
d.styles['Title'].font.bold = True
d.styles['Title'].paragraph_format.space_before = Pt(6)
d.styles['Title'].paragraph_format.space_after = Pt(6)

def p(text, lead=None, title=False, indent=False, italic=False, keep=False):
    q = d.add_paragraph(style='Title' if title else 'Normal')
    q.alignment = WD_ALIGN_PARAGRAPH.CENTER if title else WD_ALIGN_PARAGRAPH.JUSTIFY
    q.paragraph_format.keep_with_next = title or keep
    if indent:
        q.paragraph_format.first_line_indent = Cm(1)
    if lead:
        q.add_run(lead).bold = True
    q.add_run(text).italic = italic
    return q

p(', здобувачка другого (магістерського) рівня вищої освіти', lead='Шурек Юлія Костянтинівна', keep=True)
p('________________________________________', lead='Науковий керівник: ', keep=True)
p('КПІ ім. Ігоря Сікорського, Україна', keep=True)
p('ПРОГРАМНИЙ ЗАСІБ ОЦІНЮВАННЯ КОГНІТИВНОГО НАВАНТАЖЕННЯ КОРИСТУВАЧІВ ІНТЕРФЕЙСІВ', title=True)
p('Представлено програмний засіб CognitiveLoad для автоматизованого збору й аналізу даних взаємодії з вебінтерфейсами. Описано використання еталонних проходжень і формування інтегрального показника на основі поведінкових метрик та регресійної моделі, навченої за оцінками Raw NASA-TLX. Наведено попередні результати оцінювання моделі та обмеження їх інтерпретації.', lead='Анотація. ')
p('когнітивне навантаження, вебінтерфейс, поведінкові метрики, еталонне проходження, NASA-TLX.', lead='Ключові слова: ')
p(', master’s student', lead='Shurek Yuliia', keep=True)
p('________________________________________', lead='Academic supervisor: ', keep=True)
p('Igor Sikorsky Kyiv Polytechnic Institute, Ukraine', keep=True)
p('SOFTWARE TOOL FOR ASSESSING THE COGNITIVE LOAD OF INTERFACE USERS', title=True)
p('CognitiveLoad is presented as a software tool for automated collection and analysis of web interaction data. Reference task executions and an integral workload estimate based on behavioural metrics and regression trained against Raw NASA-TLX scores are described. Preliminary model evaluation results and their interpretation limits are reported.', lead='Abstract. ')
p('cognitive load, web interface, behavioural metrics, reference task execution, NASA-TLX.', lead='Keywords: ')

p('Оцінювання когнітивного навантаження користувачів потребує врахування як результатів виконання завдання, так і процесу взаємодії з інтерфейсом. Час, помилки, навігаційні переходи та рухи курсора є непрямими характеристиками, значення яких залежать від завдання й досвіду користувача [1]. Опитувальник NASA-TLX відображає суб’єктивне сприйняття навантаження [2], проте потребує участі користувача після виконання завдання. Метою роботи є автоматизація збору й аналізу показників взаємодії та формування на їх основі інтегральної оцінки для порівняння програмних інтерфейсів.', lead='Вступ. ', indent=True)
p('Розроблений засіб CognitiveLoad має клієнт-серверну архітектуру та складається із серверної частини, вебінтерфейсів адміністратора й учасника та браузерного розширення. Сервер реалізовано на C# і ASP.NET Core, вебінтерфейси - засобами Razor Pages, розширення - мовою TypeScript на основі Manifest V3. Дані зберігаються у PostgreSQL із використанням Entity Framework Core. Адміністратор налаштовує експеримент, завдання й умови їх виконання, записує еталонні проходження та переглядає результати у таблицях і на графіках; передбачено експорт у CSV.', lead='Основна частина. ', indent=True)
p('Браузерне розширення реєструє натискання, прокручування, рухи миші, активність введення та навігаційні переходи на досліджуваному сайті. Виконання пунктів завдання перевіряється за заданими умовами результату й необхідними діями. Підтримуються альтернативні еталонні шляхи; для порівняння обирається найбільш схожий за послідовністю дій. За використання вебкамери оброблення кадрів виконується локально у браузері через ONNX Runtime Web, а сервер отримує числові дані погляду та ознаки їхньої якості.', indent=True)
p('Для розрахунку оцінки використовуються час виконання, зважена частота помилок, надлишковість взаємодій, частка бездіяльності, відносна довжина траєкторії курсора, частка повторних відвідувань та ознака неуспіху. Окремий варіант моделі враховує середню тривалість перебування погляду в чвертях екрана. Відсутні вимірювання не замінюються нулями. Після перетворення та стандартизації метрики об’єднуються за допомогою лінійної регресії з регуляризацією. Цільовим значенням є середнє арифметичне шести шкал Raw NASA-TLX; прогноз обмежується діапазоном від 0 до 100. Анкетна оцінка використовується для навчання й перевірки, але не входить до ознак прогнозування.', indent=True)
p('У поточній реалізації час нормується відносно сумарного активного часу обраних еталонних шляхів. Оновлення моделі ініціюється після накопичення десяти нових придатних проходжень із NASA-TLX. Навчальні й перевірочні дані розділяються за учасниками. Кандидат застосовується лише за зменшення середньої абсолютної помилки (MAE) без збільшення кореня із середньої квадратичної помилки (RMSE). Попередні версії зберігаються, а отримані прогнози залишаються пов’язаними з версією моделі, за якою їх обчислено.', indent=True)
p('Попередню модель з абсолютним часом досліджено на наборі з 59 успішних проходжень. Для варіанта без погляду доступні 58 записів: за вкладеної групової перехресної перевірки MAE становила 8,39 бала, RMSE - 10,46 бала NASA-TLX; модель лише за часом на тих самих даних мала MAE 14,97 бала. На спільній підвибірці з 56 проходжень MAE варіантів із поглядом і без нього становила відповідно 12,29 та 11,22 бала. Отже, додавання погляду на цій підвибірці не поліпшило прогноз. Набір містить спостережені та змодельовані пов’язані записи, тому ці результати не є незалежним підтвердженням точності для нових користувачів і не переносяться на оновлену модель відносного часу.', lead='Результати. ', indent=True)
p('Розроблено програмний засіб, який поєднує налаштування експериментів, запис еталонів, автоматизований збір даних та розрахунок інтегральної оцінки. Його практичне призначення полягає у підтримці порівняльного аналізу інтерфейсів за сукупністю показників взаємодії. Оцінка характеризує навантаження, узгоджене з Raw NASA-TLX, а не пряме вимірювання когнітивних процесів. Подальша перевірка потребує незалежних проходжень реальних учасників.', lead='Висновки. ', indent=True)
p('Література', title=True)
p('1. Kosch T., Karolus J., Zagermann J., Reiterer H., Schmidt A., Woźniak P. W. A Survey on Measuring Cognitive Workload in Human-Computer Interaction. ACM Computing Surveys. 2023. Vol. 55, No. 13s. Article 283. P. 1-39.')
p('2. Hart S. G., Staveland L. E. Development of NASA-TLX (Task Load Index): Results of Empirical and Theoretical Research. Advances in Psychology. 1988. Vol. 52. P. 139-183.')
d.core_properties.title = 'Програмний засіб оцінювання когнітивного навантаження користувачів інтерфейсів'
d.core_properties.author = 'Шурек Юлія Костянтинівна'
d.core_properties.subject = 'Тези доповіді'
d.save(OUT / 'Тези_Шурек_CognitiveLoad.docx')
print('Characters:', sum(len(x.text) for x in d.paragraphs))
