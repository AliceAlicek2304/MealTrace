import 'dart:async';
import 'package:flutter/services.dart';
import '../domain/parent_otp_challenge.dart';
import 'package:flutter/material.dart';
import '../domain/parent_registration.dart';
import 'auth_controller.dart';
import '../../../core/presentation/meal_widgets.dart';

class RegisterPage extends StatefulWidget {
  const RegisterPage({super.key, required this.auth});
  final AuthController auth;
  @override
  State<RegisterPage> createState() => _RegisterPageState();
}

class _RegisterPageState extends State<RegisterPage> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _phone = TextEditingController();
  final _phoneField = GlobalKey<FormFieldState<String>>();
  final _password = TextEditingController();
  final _confirmation = TextEditingController();
  final _otp = TextEditingController();
  final _otpFocus = FocusNode();
  ParentOtpChallenge? _challenge;
  Timer? _timer;
  DateTime? _resendAt;
  int get _resendSeconds {
    final remaining = _resendAt?.difference(DateTime.now()).inMilliseconds ?? 0;
    return remaining <= 0 ? 0 : (remaining / 1000).ceil();
  }

  String? _error;
  bool _sendingOtp = false;

  String get _otpButtonLabel {
    if (_sendingOtp) return 'Đang yêu cầu mã…';
    if (_resendSeconds > 0) return 'Gửi lại sau ${_resendSeconds}s';
    return _challenge == null ? 'Gửi mã xác thực' : 'Gửi lại mã xác thực';
  }

  void _startClock() {
    _timer?.cancel();
    _timer = Timer.periodic(const Duration(seconds: 1), (timer) {
      if (!mounted) {
        timer.cancel();
        return;
      }
      if (_resendSeconds == 0 &&
          !(_challenge?.expiresAt.isAfter(DateTime.now()) ?? false)) {
        timer.cancel();
      }
      setState(() {});
    });
  }

  Future<void> _sendOtp() async {
    if (widget.auth.busy || _resendSeconds > 0) return;
    if (!_phoneField.currentState!.validate()) return;
    setState(() {
      _error = null;
      _sendingOtp = true;
      _challenge = null;
      _otp.clear();
    });
    _resendAt = DateTime.now().add(const Duration(seconds: 60));
    _startClock();
    try {
      final result = await widget.auth.requestParentOtp(_phone.text);
      if (!mounted || result == null) return;
      setState(() {
        _challenge = result;
        _resendAt = result.resendAt;
        _otp.clear();
      });
      _startClock();
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _otpFocus.requestFocus();
      });
    } finally {
      if (mounted) setState(() => _sendingOtp = false);
    }
  }

  bool _obscure = true;

  Future<void> _submit() async {
    if (widget.auth.busy || !_form.currentState!.validate()) return;
    final input = ParentRegistration(
      _name.text,
      _phone.text,
      _password.text,
      challengeId: _challenge?.id,
      otpCode: _otp.text,
    );
    setState(() => _error = input.validate(requireOtp: true));
    if (_error != null) return;
    if (!_challenge!.expiresAt.isAfter(DateTime.now())) {
      setState(() => _error = 'OTP đã hết hạn. Vui lòng gửi lại mã.');
      return;
    }
    FocusScope.of(context).unfocus();
    if (await widget.auth.registerParent(input) && mounted) {
      Navigator.of(context).pop(input.normalizedPhone);
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    _otpFocus.dispose();
    for (final controller in [_name, _phone, _password, _confirmation, _otp]) {
      controller.dispose();
    }
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: widget.auth,
    builder: (context, _) {
      final busy = widget.auth.busy;
      return PopScope(
        canPop: !busy,
        child: Scaffold(
          appBar: AppBar(title: const Text('Đăng ký phụ huynh')),
          body: Form(
            key: _form,
            child: AutofillGroup(
              child: ListView(
                padding: const EdgeInsets.all(24),
                children: [
                  const MealSectionTitle(
                    'Bắt đầu cùng MealTrace',
                    subtitle: 'Tạo tài khoản để kết nối với nhà trường',
                  ),
                  Container(
                    padding: const EdgeInsets.all(16),
                    decoration: BoxDecoration(
                      color: MealColors.lavender,
                      borderRadius: BorderRadius.circular(18),
                    ),
                    child: const Text(
                      'Đăng ký xong, đăng nhập và vào Liên kết trẻ để chọn năm học, lớp và gửi yêu cầu. Nhà trường duyệt xong, bạn có thể xem và báo vắng cho con.',
                    ),
                  ),
                  const SizedBox(height: 24),
                  TextFormField(
                    controller: _name,
                    enabled: !busy,
                    maxLength: 120,
                    autofillHints: const [AutofillHints.name],
                    decoration: const InputDecoration(labelText: 'Họ tên'),
                    textInputAction: TextInputAction.next,
                  ),
                  TextFormField(
                    key: _phoneField,
                    controller: _phone,
                    onChanged: (_) => setState(() {
                      _timer?.cancel();
                      _challenge = null;
                      _resendAt = null;
                      _otp.clear();
                    }),
                    enabled: !busy,
                    maxLength: 30,
                    keyboardType: TextInputType.phone,
                    autofillHints: const [AutofillHints.telephoneNumber],
                    decoration: const InputDecoration(
                      labelText: 'Số điện thoại',
                    ),
                    textInputAction: TextInputAction.next,
                    validator: (value) =>
                        ParentRegistration(
                              '',
                              value ?? '',
                              '',
                            ).normalizedPhone ==
                            null
                        ? 'SĐT Việt Nam không hợp lệ.'
                        : null,
                  ),
                  OutlinedButton(
                    onPressed: busy || _resendSeconds > 0 ? null : _sendOtp,
                    child: Text(_otpButtonLabel),
                  ),
                  if (_challenge != null) ...[
                    Text(_challenge!.message),
                    TextFormField(
                      controller: _otp,
                      focusNode: _otpFocus,
                      enabled: !busy,
                      maxLength: 6,
                      keyboardType: TextInputType.number,
                      inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                      autofillHints: const [AutofillHints.oneTimeCode],
                      decoration: InputDecoration(
                        labelText: 'Mã xác thực (6 chữ số)',
                        helperText:
                            _challenge!.expiresAt.isAfter(DateTime.now())
                            ? 'Mã có hiệu lực 5 phút. Gửi lại sẽ vô hiệu mã cũ.'
                            : 'Mã đã hết hạn. Vui lòng gửi lại OTP.',
                        helperMaxLines: 2,
                      ),
                    ),
                  ],
                  TextFormField(
                    controller: _password,
                    enabled: !busy,
                    maxLength: 128,
                    obscureText: _obscure,
                    autocorrect: false,
                    enableSuggestions: false,
                    autofillHints: const [AutofillHints.newPassword],
                    decoration: InputDecoration(
                      labelText: 'Mật khẩu',
                      helperText:
                          '12–128 ký tự: chữ hoa, chữ thường, số, ký tự đặc biệt.',
                      helperMaxLines: 3,
                      suffixIcon: IconButton(
                        onPressed: busy
                            ? null
                            : () => setState(() => _obscure = !_obscure),
                        tooltip: _obscure ? 'Hiện mật khẩu' : 'Ẩn mật khẩu',
                        icon: Icon(
                          _obscure
                              ? Icons.visibility_outlined
                              : Icons.visibility_off_outlined,
                        ),
                      ),
                    ),
                    textInputAction: TextInputAction.next,
                  ),
                  TextFormField(
                    controller: _confirmation,
                    enabled: !busy,
                    maxLength: 128,
                    obscureText: _obscure,
                    autocorrect: false,
                    enableSuggestions: false,
                    autofillHints: const [AutofillHints.newPassword],
                    decoration: const InputDecoration(
                      labelText: 'Nhập lại mật khẩu',
                    ),
                    validator: (value) => value != _password.text
                        ? 'Hai mật khẩu chưa khớp.'
                        : null,
                    textInputAction: TextInputAction.done,
                    onFieldSubmitted: (_) => _submit(),
                  ),
                  if (_error != null || widget.auth.message != null)
                    Semantics(
                      liveRegion: true,
                      child: Text(
                        _error ?? widget.auth.message!,
                        style: TextStyle(
                          color: Theme.of(context).colorScheme.error,
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ),
          bottomNavigationBar: SafeArea(
            child: Padding(
              padding: EdgeInsets.fromLTRB(
                16,
                16,
                16,
                16 + MediaQuery.viewInsetsOf(context).bottom,
              ),
              child: FilledButton(
                onPressed: busy ? null : _submit,
                child: Text(
                  busy && !_sendingOtp
                      ? 'Đang đăng ký…'
                      : 'Tạo tài khoản phụ huynh',
                ),
              ),
            ),
          ),
        ),
      );
    },
  );
}
