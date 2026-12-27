(module
  ;; price in kurus, percent 0-100
  (func (export "discounted") (param $price i32) (param $percent i32) (result i32)
    local.get $price
    i32.const 100
    local.get $percent
    i32.sub
    i32.mul
    i32.const 100
    i32.div_s))
